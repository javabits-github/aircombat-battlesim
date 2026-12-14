using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AirCombat.Web.Tests;

/// <summary>
/// C8 - smoke tests for the *published* web bundle. The rest of this project pins the
/// front-end's C# logic (data loading, projection, rendering rules, the sim->frame bridge)
/// against the build output; these two pin the deployed artifact itself: that
/// <c>dotnet publish</c> produces a complete, correctly wired bundle (the .NET 10 WASM
/// layout - fingerprinted <c>.wasm</c> assemblies, the JS host, pre-compressed siblings,
/// the embedded data inside the app assembly), and that the real dev server serves it
/// (the app shell, the bootstrap script, the runtime wasm, the SPA deep-link fallback).
///
/// <para>Residual gap (documented in the CHANGELOG + plan): nothing here <i>executes</i>
/// the WASM in a browser - this environment and CI carry no browser tooling, and the plan
/// sized C8 as low-risk. A Playwright headless-browser test is the documented follow-up
/// if in-browser execution ever needs pinning.</para>
///
/// <para>Both tests are Slow: one publish run (~10-30 s) and one dev-server boot
/// (~10-20 s). The dev-server test runs <c>dotnet run --no-build</c>, so it needs the
/// project already built in the test host's own configuration - which <c>dotnet test</c>
/// and CI both guarantee.</para>
/// </summary>
public class WebBundleSmokeTests
{
    // The "App url: http://..." line WasmAppHost prints once it is listening. --no-launch-profile
    // also binds https with the (untrusted) dev certificate - take the http line.
    private static readonly Regex AppUrlRegex = new(@"App url:\s+(http://\S+)", RegexOptions.Compiled);

    private static readonly Regex BootstrapScriptRegex =
        new(@"_framework/blazor\.webassembly\.[a-z0-9]+\.js", RegexOptions.Compiled);

    // --- helpers ---------------------------------------------------------------

    /// <summary>The repo root, found by walking up from the test's own output directory.</summary>
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AirCombat.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException(
            "could not find the repo root (AirCombat.slnx) above the test output directory");
    }

    /// <summary>
    /// The configuration the test host itself runs under (<c>bin/Debug|Release/net10.0</c>),
    /// so the child dotnet commands reuse the already-built outputs.
    /// </summary>
    private static string CurrentConfiguration()
    {
        var m = Regex.Match(AppContext.BaseDirectory.Replace('\\', '/'), "/bin/([^/]+)/net");
        return m.Success ? m.Groups[1].Value : "Debug";
    }

    /// <summary>True when <paramref name="haystack"/> contains <paramref name="needle"/> as UTF-8 bytes.</summary>
    private static bool ContainsUtf8(byte[] haystack, string needle)
        => haystack.AsSpan().IndexOf(Encoding.UTF8.GetBytes(needle)) >= 0;

    /// <summary>
    /// Run <c>dotnet</c> with the given arguments to completion, capturing both streams.
    /// Fails via a <see cref="TimeoutException"/> if the deadline passes (the child is killed).
    /// </summary>
    private static async Task<(int ExitCode, string Output)> RunDotNetCapturedAsync(
        string[] args, string workDir, TimeSpan timeout)
    {
        using var process = new Process();
        process.StartInfo.FileName = "dotnet";
        foreach (var arg in args)
        {
            process.StartInfo.ArgumentList.Add(arg);
        }

        process.StartInfo.WorkingDirectory = workDir;
        process.StartInfo.RedirectStandardOutput = true;
        process.StartInfo.RedirectStandardError = true;
        process.Start();

        // Drain both pipes from the start (a full stderr buffer would deadlock the child).
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();

        var finished = await Task.WhenAny(process.WaitForExitAsync(), Task.Delay(timeout));
        if (!process.HasExited)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Already gone (or not ours to kill) - the timeout below is the real signal.
            }

            await process.WaitForExitAsync(); // the kill closes the pipes; the readers drain
            throw new TimeoutException($"dotnet {string.Join(' ', args)} exceeded {timeout}");
        }

        var texts = await Task.WhenAll(stdout, stderr);
        return (process.ExitCode, texts[0] + "\n" + texts[1]);
    }

    // --- the tests ---------------------------------------------------------------

    [Trait("Category", "Slow")]
    [Fact]
    public async Task Publish_Produces_A_Complete_Web_Bundle()
    {
        var root = FindRepoRoot();
        var config = CurrentConfiguration();
        var outDir = Path.Combine(Path.GetTempPath(), "aircombat-c8-" + Guid.NewGuid().ToString("N"));

        var (exit, output) = await RunDotNetCapturedAsync(
            ["publish", Path.Combine(root, "src", "AirCombat.Web"), "-c", config, "-o", outDir, "--nologo"],
            root, TimeSpan.FromMinutes(5));
        Assert.True(exit == 0, $"dotnet publish failed (exit {exit}):\n{output}");

        try
        {
            // --- the root artifacts: runtime config, host entry, deployment manifests ---
            var runtimeConfigPath = Path.Combine(outDir, "AirCombat.Web.runtimeconfig.json");
            Assert.True(File.Exists(runtimeConfigPath), "the publish has no runtimeconfig.json");
            using (var doc = JsonDocument.Parse(File.ReadAllText(runtimeConfigPath)))
            {
                var runtimeOptions = doc.RootElement.GetProperty("runtimeOptions");
                Assert.Equal("net10.0", runtimeOptions.GetProperty("tfm").GetString());
                var frameworks = runtimeOptions.GetProperty("includedFrameworks")
                    .EnumerateArray()
                    .Select(f => f.GetProperty("name").GetString())
                    .ToList();
                Assert.Contains("Microsoft.NETCore.App", frameworks);
            }

            Assert.True(File.Exists(Path.Combine(outDir, "dotnet.js")), "the publish has no host entry script");
            Assert.True(File.Exists(Path.Combine(outDir, "web.config")), "the publish has no IIS deployment artifact");
            Assert.True(
                File.Exists(Path.Combine(outDir, "AirCombat.Web.staticwebassets.endpoints.json")),
                "the publish has no static-web-assets endpoints manifest");

            // --- index.html: the wiring is resolved (no fingerprint placeholders left) ---
            var html = File.ReadAllText(Path.Combine(outDir, "wwwroot", "index.html"));
            Assert.Contains("<div id=\"app\">", html);
            Assert.DoesNotContain("#[.{fingerprint}]", html);
            Assert.Contains("js/view.js", html);
            Assert.Contains("css/app.css", html);
            Assert.Contains("integrity=\"sha256-", html); // SRI on the host script
            // E2: the shell's base is relative - the same bundle resolves from the dev
            // server's root and from a static host's subpath (the GitHub Pages project
            // site). An absolute base would 404 every asset there.
            Assert.Contains("<base href=\"./\" />", html);
            Assert.True(
                BootstrapScriptRegex.IsMatch(html),
                "the published index.html references no fingerprinted blazor.webassembly bootstrap script");

            // --- _framework: the .NET 10 WASM payload ---
            var frameworkDir = Path.Combine(outDir, "wwwroot", "_framework");
            var runtimeWasm = Assert.Single(Directory.GetFiles(frameworkDir, "dotnet.native.*.wasm"));
            Assert.True(
                new FileInfo(runtimeWasm).Length > 1_000_000,
                "the Mono runtime wasm is implausibly small — the bundle is not a real runtime");
            Assert.Single(Directory.GetFiles(frameworkDir, "System.Private.CoreLib.*.wasm"));
            Assert.Single(Directory.GetFiles(frameworkDir, "AirCombat.Core.*.wasm")); // Core flows into the bundle
            Assert.Single(Directory.GetFiles(frameworkDir, "AirCombat.Web.*.wasm")); // the app assembly
            Assert.Single(Directory.GetFiles(frameworkDir, "blazor.webassembly.*.js"));
            Assert.Single(Directory.GetFiles(frameworkDir, "dotnet.runtime.*.js"));
            Assert.Single(Directory.GetFiles(frameworkDir, "dotnet.native.*.js"));
            Assert.Equal(3, Directory.GetFiles(frameworkDir, "icudt_*.dat").Length); // CJK / EFIGS / no_CJK
            Assert.True(
                Directory.GetFiles(frameworkDir, "*.wasm").Length >= 30,
                "expected the full framework assembly set in _framework");

            // --- pre-compressed siblings: every served asset ships .gz + .br (static hosts
            // serve the compressed variants; the uncompressed copy is the fallback) ---
            foreach (var file in Directory.EnumerateFiles(
                         Path.Combine(outDir, "wwwroot"), "*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(file);
                if (ext is not (".wasm" or ".js" or ".css" or ".html" or ".dat"))
                {
                    continue; // images are already compressed (favicon.png)
                }

                Assert.True(File.Exists(file + ".gz"), $"missing gzip sibling: {Path.GetFileName(file)}");
                Assert.True(File.Exists(file + ".br"), $"missing brotli sibling: {Path.GetFileName(file)}");
            }

            // --- the embedded data ships inside the app assembly. The published assemblies
            // are true wasm binaries (not loadable PEs), so the check is a byte scan: the
            // resource names are plain UTF-8 in the binary - the lowercase data/ file names
            // per the csproj's LogicalName convention (DataCatalog finds them by prefix). ---
            var appWasm = File.ReadAllBytes(Assert.Single(Directory.GetFiles(frameworkDir, "AirCombat.Web.*.wasm")));
            foreach (var resource in new[]
                     {
                         "AirCombat.Web.Data.aircraft.fencer.json",
                         "AirCombat.Web.Data.missiles.aim120d.json",
                         "AirCombat.Web.Data.maps.hills.json",
                         "AirCombat.Web.Data.maps.samos.json",
                     })
            {
                Assert.True(
                    ContainsUtf8(appWasm, resource),
                    $"the published app assembly does not carry the embedded resource {resource}");
            }
        }
        finally
        {
            try
            {
                Directory.Delete(outDir, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort: the temp dir is disposable either way.
            }
        }
    }

    [Trait("Category", "Slow")]
    [Fact]
    public async Task Dev_Server_Serves_The_Viewer()
    {
        var root = FindRepoRoot();
        var config = CurrentConfiguration();

        // The runtime wasm's fingerprinted name, read from the build output the dev server
        // serves from (the fingerprint is content-derived - the same name publish ships).
        var buildFrameworkDir = Path.Combine(root, "src", "AirCombat.Web", "bin", config, "net10.0", "wwwroot", "_framework");
        var runtimeWasmName = Path.GetFileName(
            Assert.Single(Directory.GetFiles(buildFrameworkDir, "dotnet.native.*.wasm")));

        // No launch profile: launchSettings pins port 5164, which a developer's own dev
        // server may hold - the test takes the random port WasmAppHost announces instead.
        using var process = new Process();
        process.StartInfo.FileName = "dotnet";
        foreach (var arg in new[]
                 {
                     "run", "--project", Path.Combine(root, "src", "AirCombat.Web"),
                     "-c", config, "--no-build", "--no-launch-profile",
                 })
        {
            process.StartInfo.ArgumentList.Add(arg);
        }

        process.StartInfo.WorkingDirectory = root;
        process.StartInfo.RedirectStandardOutput = true;
        process.StartInfo.RedirectStandardError = true;
        process.Start();

        var gate = new object();
        var stdoutText = new StringBuilder();
        var stderrText = new StringBuilder();
        var drainOut = Task.Run(() => DrainAsync(process.StandardOutput, stdoutText, gate));
        var drainErr = Task.Run(() => DrainAsync(process.StandardError, stderrText, gate));

        // The proxy-free client: loopback must never route through a dev-box proxy.
        using var handler = new HttpClientHandler { UseProxy = false };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };

        try
        {
            // Wait for the "App url:" line (up to 90 s).
            string? baseUrl = null;
            var watch = Stopwatch.StartNew();
            while (baseUrl is null && watch.Elapsed < TimeSpan.FromSeconds(90))
            {
                lock (gate)
                {
                    var m = AppUrlRegex.Match(stdoutText.ToString());
                    if (m.Success)
                    {
                        baseUrl = m.Groups[1].Value;
                    }
                }

                if (baseUrl is null)
                {
                    await Task.Delay(200);
                }
            }

            if (baseUrl is null)
            {
                if (process.HasExited)
                {
                    await Task.WhenAll(drainOut, drainErr);
                    string exitedTail;
                    lock (gate)
                    {
                        exitedTail =
                            $"the dev server exited (exit {process.ExitCode}) before announcing an App url:\n" +
                            $"{stdoutText}\n--- stderr ---\n{stderrText}";
                    }

                    Assert.Fail(exitedTail);
                }
                else
                {
                    string timeoutTail;
                    lock (gate)
                    {
                        timeoutTail = $"the dev server did not announce an App url within 90 s:\n{stdoutText}";
                    }

                    Assert.Fail(timeoutTail);
                }
            }
            else
            {
                http.BaseAddress = new Uri(baseUrl);

                // A failed request against a served app is a *server-side* fault, and the
                // cause is only in the dev server's own log - so attach that log to the
                // failure. (Found on the GitHub runner: GET / returned 500 there while the
                // same build served 200 locally and on the Gitea runner; without the
                // server output the 500 was untraceable from CI.)
                try
                {
                    // The app shell.
                    var home = await http.GetStringAsync("/");
                    Assert.Contains("<div id=\"app\">", home);
                    Assert.Contains("blazor.webassembly", home);

                    // The bootstrap script the shell references (the server resolves the fingerprint).
                    var bootstrap = BootstrapScriptRegex.Match(home);
                    Assert.True(bootstrap.Success, "the served index.html references no fingerprinted bootstrap script");
                    using (var bootResp = await http.GetAsync(bootstrap.Value))
                    {
                        Assert.True(bootResp.IsSuccessStatusCode, $"bootstrap script -> {(int)bootResp.StatusCode}");
                        Assert.Contains("javascript", bootResp.Content.Headers.ContentType?.MediaType ?? "");
                    }

                    // The app's own assets.
                    foreach (var asset in new[] { "js/view.js", "css/app.css" })
                    {
                        using var resp = await http.GetAsync(asset);
                        Assert.True(resp.IsSuccessStatusCode, $"{asset} -> {(int)resp.StatusCode}");
                    }

                    // The runtime wasm - the big file the browser fetches at boot. HEAD only.
                    using var headRequest = new HttpRequestMessage(HttpMethod.Head, "_framework/" + runtimeWasmName);
                    using var wasmResponse = await http.SendAsync(headRequest);
                    Assert.True(wasmResponse.IsSuccessStatusCode, $"runtime wasm -> {(int)wasmResponse.StatusCode}");

                    // SPA deep-link fallback: the viewer is a single-page app - an unknown route must
                    // serve the shell, not 404 (the csproj's StaticWebAssetSpaFallbackEnabled).
                    var deep = await http.GetStringAsync("/viewer/some/deep/route");
                    Assert.Contains("<div id=\"app\">", deep);
                }
                catch (Exception ex)
                {
                    string serverTail;
                    lock (gate)
                    {
                        serverTail = $"{stdoutText}\n--- stderr ---\n{stderrText}";
                    }

                    Assert.Fail(
                        $"a request to the dev server failed ({ex.GetType().Name}: {ex.Message}).\n" +
                        $"base url: {baseUrl}\n--- the dev server's log ---\n{serverTail}");
                }
            }
        }
        finally
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Already gone - nothing to tear down.
                }
            }

            await process.WaitForExitAsync();
            await Task.WhenAll(drainOut, drainErr);
        }
    }

    private static async Task DrainAsync(StreamReader reader, StringBuilder sink, object gate)
    {
        while (await reader.ReadLineAsync() is { } line)
        {
            lock (gate)
            {
                sink.AppendLine(line);
            }
        }
    }
}
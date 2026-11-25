using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using AirCombat.Web;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<BattleViewer>("#app");

await builder.Build().RunAsync();

// The tests that exercise the console I/O seam (ProgramTests, ScreenTests) redirect the
// global Console.Out / Console.Error to capture what the front-end writes. xunit runs test
// classes in parallel by default, so two such tests in different classes would race on the
// single global console and flake. This project is small, so disable parallelization to keep
// those tests deterministic.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

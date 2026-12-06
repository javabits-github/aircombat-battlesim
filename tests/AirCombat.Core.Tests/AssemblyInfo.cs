// xunit runs test classes in parallel by default. The Slow canaries (the 100-seed
// OutcomeDistribution matrices and the ~27-min MutationCheck) are CPU-bound and, in
// parallel with the scale benchmark (ScaleBenchmarkTests), inflate its wall-clock
// per-tick reading past the 15 ms budget even though the uncontended tick is ~8 ms.
// Disabling parallelization serializes the classes so the benchmark always measures the
// uncontended cost (its best-of-N retry is a second, independent guard); a genuine
// regression still fails every sample.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

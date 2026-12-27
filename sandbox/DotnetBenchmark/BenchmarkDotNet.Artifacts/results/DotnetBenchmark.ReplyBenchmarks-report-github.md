```

BenchmarkDotNet v0.15.8, macOS Sequoia 15.4.1 (24E263) [Darwin 24.4.0]
Apple M2 Pro, 1 CPU, 12 logical and 12 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), Arm64 RyuJIT armv8.0-a

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method | Content    | Mean     | Error     | StdDev    | Gen0     | Gen1    | Gen2   | Allocated  |
|------- |----------- |---------:|----------:|----------:|---------:|--------:|-------:|-----------:|
| **Append** | **code**       | **8.049 ms** | **1.2738 ms** | **0.0698 ms** | **234.3750** | **46.8750** |      **-** | **2453.35 KB** |
| **Append** | **paragraphs** | **1.152 ms** | **0.8681 ms** | **0.0476 ms** |  **62.5000** |  **7.8125** | **1.9531** |  **937.18 KB** |

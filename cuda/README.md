# Which check should the assistant run first?

The closest match in memory points to a plan change. Today's export spent 18 minutes waiting on session 142. Which clue should the assistant follow?

This standalone exercise uses synthetic cases and a two-coordinate query vector `[1, 0]`. Run it from the repository root with the .NET 10 SDK. The C# path needs no server, credentials, external packages or GPU.

```console
dotnet run --project cuda -c Release -- --test --count 2
dotnet run --project cuda -c Release -- --weight 0 --count 4
dotnet run --project cuda -c Release -- --fit --count 4
```

## Read the result

- **Saturday** selects the plan lesson with a cosine of 1.00. **Today** selects a blocking check. A known blocker and a wait of at least 300 seconds take priority even when plan signals conflict.
- **Missing** asks for evidence. A historical match alone cannot select a check.
- With four candidates, **Today** switches from check #2 to #3 when you fit a weight. Check #3 has a better verified replay rate. The perfect but unapproved match #4 stays excluded.

[Ranking.cs](Ranking.cs) requires an approved check that matches the current diagnosis and has a cosine of at least 0.70. Only then does the replay rate influence the ranking. Use `--weight` from 0 to 1 (default 0.30) or [fit one weight](TRAINING.md) with `--fit`. Set `--count` from 2 to 1,000,000 (default 100,000). Additional candidates come from a fixed seed.

## Optional CUDA run

Use a CUDA-capable NVIDIA GPU, matching driver and CUDA Toolkit with a supported C++ compiler. Build the managed app first.

```console
dotnet build cuda -c Release
```

Compile the native library from a trusted checkout. On Linux run

```sh
nvcc -std=c++17 -O2 -shared -Xcompiler -fPIC cuda/SaturdayVectors.cu -o cuda/bin/Release/net10.0/libSaturdayVectors.so
```

On Windows use an x64 Native Tools Command Prompt.

```bat
nvcc -std=c++17 -O2 -shared cuda\SaturdayVectors.cu -o cuda\bin\Release\net10.0\SaturdayVectors.dll
```

Run the comparison on the same machine.

```console
dotnet run --project cuda -c Release --no-build -- --gpu --fit --count 100000
```

[Cuda.cs](Cuda.cs) loads the native library beside `SaturdayRanking.dll` only with `--gpu`. [The kernel](SaturdayVectors.cu) calculates one cosine per thread. C# fits the weight, checks evidence and selects the winner. Each GPU score must be finite and match the CPU within 0.00001. All selected checks must agree. Invalid arguments exit with code 2. GPU loading, runtime or parity failures exit with code 3.

Compare the reported elapsed times at several batch sizes. The GPU measurement includes loading, allocation, both transfers, synchronization and cleanup. The CPU and GPU timings exclude case generation, fitting, parity checks and final selection. For tiny vectors, copying the batch can cost more than the arithmetic. Repeat each size before drawing performance conclusions.

## Did the GPU change the answer?

[Read the 21-trial console log](CUDA-results-20261222-232324-809.txt) from the [tested revision](https://github.com/mfuller333/SaturdayExportII/tree/89353e207b7be46aa4ea8b5172248a12ff04662f/cuda). The December 22, 2026 run used an NVIDIA GeForce RTX 4070 Laptop GPU, driver 597.01, CUDA 13.2 and .NET 10.0.14 on Windows.

The CPU and GPU agreed on all 84 choices, including when to ask for more evidence. Each trial compared the scores for one batch, then applied the same C# rules to four synthetic cases. Across 3,302,322 pair comparisons including repeats, the largest reported absolute difference was 0.0000000596. The lab allows 0.00001.

| Vector pairs | Trial 1 (ms) | Trial 2 (ms) | Trial 3 (ms) | Median (ms) |
| ---: | ---: | ---: | ---: | ---: |
| 2 | 665.325 | 75.392 | 71.077 | 75.392 |
| 4 | 77.479 | 85.407 | 86.949 | 85.407 |
| 255 | 87.932 | 82.110 | 83.615 | 83.615 |
| 256 | 78.175 | 83.838 | 77.083 | 78.175 |
| 257 | 78.747 | 75.820 | 83.368 | 78.747 |
| 100,000 | 77.821 | 84.091 | 76.038 | 77.821 |
| 1,000,000 | 80.383 | 80.590 | 179.720 | 80.590 |

Each trial launched a new process. Timing started inside the app immediately before the CUDA call and included library loading, allocation, transfers, synchronization and cleanup. All trials are shown, including the first call at 665.325 ms and the last at 179.720 ms. Three runs per size tell us little about steady-state latency. This log contains no paired CPU timings, so it cannot establish a GPU speedup.

### Repeat the comparison

Build the C# app and native library as shown above. From the repository root, run these commands in PowerShell. The three sizes around 256 test the boundary between one and two CUDA thread blocks.

```powershell
$app = './cuda/bin/Release/net10.0/SaturdayRanking.dll'
dotnet $app --test --fit --count 4
if ($LASTEXITCODE -ne 0) { throw 'CPU checks failed' }

foreach ($size in 2, 4, 255, 256, 257, 100000, 1000000) {
    foreach ($trial in 1..3) {
        Write-Host "Batch $size | trial $trial"
        dotnet $app --gpu --fit --count $size
        if ($LASTEXITCODE -ne 0) {
            throw "CUDA comparison failed for batch $size, trial $trial"
        }
    }
}
```

The original test runner condensed each successful call into a single line. This loop prints the app’s full output, including the CPU reference time and the four decisions. A nonzero exit stops the loop. Hardware and timing will vary.

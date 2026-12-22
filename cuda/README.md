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

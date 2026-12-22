# Teach the assistant which check to try first

Start with the [five-agent investigation](../lab/README.md). The main app answers **what to investigate**. In this separate exercise the assistant already has evidence of blocking. Suppose two approved checks look useful. Which do you try first?

## Start with the counterexample

Run from the repository root with the .NET 10 SDK.

```console
dotnet run --project cuda -c Release -- --weight 0 --count 4
dotnet run --project cuda -c Release -- --fit --count 4
```

| Check | Similarity | Earlier verified outcomes | Score at 30% replay weight |
| --- | ---: | ---: | ---: |
| Plan replay | 1.00 | 20 of 20 | Excluded by current evidence |
| Blocking A | 0.80 | 12 of 20 | 0.740 |
| Blocking B | 0.76 | 24 of 25 | 0.820 |
| Unreviewed blocking check | 1.00 | 25 of 25 | Excluded by approval |

[Ranking.cs](Ranking.cs) first enforces evidence, approval and minimum similarity. For eligible candidates only, the score combines the cosine similarity and the fraction of earlier replays that reviewers verified.

```csharp
return (1 - weight) * similarity + weight * verifiedReplayRate;
```

With zero weight, A wins. With 30% weight, B wins. B has a slightly weaker match and a much better track record. The replay counts and outcomes are invented. In a real evaluation, record what “verified” means, minimum sample size and how old evidence can be. A lucky first replay and a long record of success should carry different levels of confidence.

## Fit one number

[Calibration.cs](Calibration.cs) contains ten synthetic pairs. Each has an independently specified preferred candidate and only the features available at decision time. Test 21 replay weights from 0 to 1 in steps of 0.05 using cases 01–06. Choose the smallest weight with the most correct first picks. Equal candidate scores favor A.

Freeze that weight before scoring cases 07–10. The selected value is 0.30. On these four later cases, cosine alone gets two right and the fitted score gets three. Inspect case 10. History convinces the ranker to switch from a correct A to an incorrect B. Save that mistake for the next review.

These numbers demonstrate a supervised fitting procedure with a deliberate failure. Ten invented cases cannot establish real-world accuracy. This experiment keeps the fitted number in memory for the run. It never modifies the five-agent app, approves advice or updates language model weights.

## Take it further

1. Hold the later cases aside. Add older reviewed examples with equal similarity and unequal histories. Refit and see if the preferred weight changes.
2. Keep the same split and test a different policy for small samples. Never include a case’s own outcome in its historical rate.
3. Run the [optional native CUDA batch](README.md) and compare it with the CPU. Only the cosine calculation moves to the GPU. A changed diagnosis or a missing approval must still exclude a recommendation.
4. Record time to the first useful check, mistakes on held-out incidents and how often the system abstains. Before deployment, review regressions and version the training cutoff, rule set, weights and test results together.

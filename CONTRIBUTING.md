# Contributing to Coastal Approach

## Report a bug

Open a GitHub issue with the game or commit version, your OS, the scenario and difficulty, and the steps to reproduce the issue. For a scheduled shift, include the traffic seed and the clearances or elapsed time that led to the problem. Screenshots are helpful for radar and interface issues.

## Set up and test

Install the .NET 8 SDK to work on the simulation. From the repository root, run:

```powershell
./scripts/check.ps1
```

The same checks run in GitHub Actions for pull requests into `main`. For radar, input, or other Unity changes, also follow the [Unity setup instructions](README.md#start-in-unity) and describe what you tested in the editor or Windows player.

Edit simulation code in `Unity/Assets/ATC/Core`. The independent .NET project compiles that same source. Keep Unity `.meta` files with their assets and leave build output, editor caches, and local saves out of commits.

## Open a pull request

1. Create a feature branch from the latest `main`, using your fork if you need one.
2. Keep the changes focused. Describe the behavior you changed, how to verify it, and any relevant scenario seed or screenshots.
3. Open the pull request against `main`. Changes from contributors require approval from the repository owner, [@icodeintx](https://github.com/icodeintx).

Contributions are accepted under the project's [MIT License](LICENSE). Include third-party material only when its license permits redistribution and include its required attribution.

# R28 controlled method replay

Use .NET 10 and a local Mono.Cecil assembly. Run from this directory with the
unmodified d4e8fc3 output first and the updated game-parity output second.

```powershell
dotnet run --project Replay.csproj "-p:CecilPath=C:/path/to/Mono.Cecil.dll" -- C:/path/to/baseline.dll C:/path/to/candidate.dll
```

The test reuses each method's CIL bytes, local layout and exception clauses,
resolving member tokens to small test collaborators. It executes the branches
of 045C and 045E with controlled armor remainders (including checks against
the old DLL), 03E4 at collision boundaries, team selection and presentation
0680/0688/0689, preview 01C5, plant step 034D, tint 0128 and TMP position 07D3.
A logged input of -1 means the downstream method was never called.

These tests cover the specific interactions in the fixture. They supply the
armor amounts and collision boxes, and do not simulate Unity timing, actual
enemy attributes, renderer state or operating-system touch delivery.

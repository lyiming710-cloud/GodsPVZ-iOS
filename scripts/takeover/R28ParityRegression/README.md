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

TalentCases also exercises KillEvent, the four layers of sunflower healing,
knight taunt dispatch, projectile and blast damage, chill multipliers,
devour selection, barrel storage and spending, crossbow buff dispatch,
and both the standalone and inlined starfruit damage reduction. The 155
assertions include 100 cell/layer combinations and 12 negative controls.
The original and updated assemblies have to be passed in that order.
GetATK supplies 100 and defense is zero for the damage comparisons. Healed,
AddBuff and the knight taunt are observed at the call boundary.
An additional 31 checks call the ice animation callback and the sword
kill and formation handlers with controlled inputs, for 186 assertions
in the plant suite. These do not assert that animation events fire.

An optional third argument points at the unmodified PC `Raw/jsons/PlantData/Skills`
directory. This replays `SkillManager.UpdataSkill`, `SkillData.Clone` and the
candidate's own `SkillData.Fixes` on the 512 numbered tables. Each route
must reproduce all 13 source values for levels 1 to 9. Data is indexed
by file number including unused entries. Replaying the tables does not
establish that every entry is usable or that every effect runs in a scene.
See [plant findings](PLANTS.md) for the source comparisons and scope.

These tests cover the specific interactions in the fixture. They supply the
armor amounts and collision boxes, and do not simulate Unity timing, actual
enemy attributes, renderer state or operating-system touch delivery.

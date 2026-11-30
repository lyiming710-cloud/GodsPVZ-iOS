# R28 植物与僵尸特殊功能专项

本轮游戏 DLL 沿用 R28 `9081408a…f364`，SDK 沿用 `51f72bcd…c2b`，没有新增游戏方法补丁。

已实际完成 20 个方法、3,285 个受控状态的候选原始 CIL 与原版 PC 机器码对照。返回值、状态和调用顺序均无差异。原版调用者没有被替换；Unity API、被调用的游戏方法和对象图中未执行的部分是明确列出的受控契约。该结果不证明这些被调用方法或整个游戏的行为正确。

范围包括技能充能、层数与持续时间、手动索敌入口、治疗、巨噬花吞噬与储存值、特殊伤害系数、元素防具门、梯子放置开始、撑杆跳跃开始/结束、雪兽体力消耗/恢复/清理引用。原版本来为空的 `PC_Chomperviking`、`SkillManager.Function11` 保持空实现。

输入中既有合成边界，也有原版技能等级与序列化默认值。原配置表包含未命名占位条目，它们只算边界数据，不能据此宣称对应植物可玩。各类数量在 `CONTROLLED-RESULTS.json` 中分列；3,285 是场景数，20 才是方法数。

其中 434 个合成边界、64 个具名植物配置和 27 个技能等级场景合计 525 个；另 2,760 个为未命名序列化占位条目，仅保留边界记录，后续不围绕占位条目扩测。110 个入口清单中，20 个已有本轮受控结果，90 个仍待执行。

18 个实际改坏字节的 DLL 变体均已被检出。每个变体仍通过原来的冻结类型检查，而且至少一个正常执行用例的返回值或状态发生变化。此证据仅用于说明这套专项比较能识别所列行为错误，不代表所有可能错误均可检出。物理变体保存在本机目录，归档保存了可从固定 DLL 重建的全部字节差分、执行结果和日志。

## 真实 Unity 专项

新增 `scripts/actions/GodsPVZSpecialAuditR28.cs`，一次执行 18 个受控实例场景。它在 MainMenu 实际启动后，克隆原始植物/僵尸预制体，明确设置测试状态并调用实际游戏方法；技能 UI、Animator、治疗飘字等被调用实现也实际执行，没有挂钩或替换。

这些实例处于隔离的非活动根对象下；植物原始 Awake 由测试入口显式调用。不会把状态值验证称为连续动画、正常寻路或正常解锁关卡通过。测试会记录全部 18 个场景的异常，单项失败后继续收集本批其他结果，最后按实际结果退出。

工作流 `startup-r28-special-functions.yml` 使用现有 R28 环境准备，集中执行这批专项。已注册入口 `bulk401-startup-runtime-gate.yml` 默认选择 `special_functions`。需要打包时，可用同一入口选择 `diagnostic_ipa`，调用已保存的导出模板。

首轮 [Run 40919742494](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/40919742494) 启动了真实 Unity。18 项都在准备实例时退出。工作流漏掉了上一轮游玩用的预制体序列化输入。探针又依赖未载入的组件 ID，因而把 CherryBlaster 选为狙击豌豆，把 ArmedFlag 选为普通僵尸，并找不到其他较高 ID 的预制体。该轮没有测到技能方法的结果。

下一轮直接复用 [Run 40794439817](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/40794439817) 留存的已准备预制体，沿用独立导入步骤。探针通过游戏资源路径加载具体预制体，核对实例 ID 后执行现有 18 个场景。已有受控算法结果继续有效。

[Run 46274629435](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46274629435) 运行了全部 18 项，16 项通过。两项在测试对象搭建时失败。治疗场景误用了 `Map` 的无参构造，雪兽则从动画子对象取 Animator，组件实际位于预制体根对象。探针现已用 `Map(3, 3)` 构造棋盘并从根组件取雪兽 Animator。后续可用 `special_cases` 只补测这两项。

原始报告 `ACTUAL-UNITY-46274629435.json` 保存两项异常和全部通过项。Animator 未播放控制器、音源禁用的警告也保留。通过项的范围是实际方法的受控执行及状态变化，动画与音频效果仍需在游玩中观察。

[Run 46276184925](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46276184925) 只补跑上述两项并通过。向日葵九个目标都从 100 恢复到 160 点生命。雪兽体力从 10 降为 0，休息标志为真。两次运行使用同一个游戏 DLL，合计覆盖 18 个通过的受控场景。原始结果保存在 `ACTUAL-UNITY-46276184925.json`。

## 2026-11-30 非真机修复阶段

[诊断 IPA 运行 46277756522](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46277756522) 已取消，停在导出任务的磁盘准备，未到 Unity 导出。接下来的工作以桌面可复现问题为先。

新增 `desktop_ui` 专项。它使用真实鼠标输入从主菜单打开植物、僵尸图鉴，再进入当前解锁的冒险关卡，依次选卡、确认、推进对话、种植、观察自然波次、暂停、继续和确认返回。新存档由游戏原有接口创建。旧的复杂关卡观察和 18 项技能结果沿用。当前运行 [46286048371](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46286048371) 使用提交 `7da76fd`。

首轮鼠标实测打开了狙击豌豆详情，截图中可见模型、属性、技能和充能数据。随后测试从详情返回了植物列表，漏掉了返回图鉴首页的一次点击，未到僵尸图鉴。修正后的路线分别使用详情的 `ClosePlantDetial` 和列表的 `ReturnHome`。首轮的完整操作与异常记录在 `ACTUAL-DESKTOP-UI-46286048371.json`。

[第二轮桌面实测 46287710405](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46287710405) 确认植物详情关闭后卡片重新出现。两个返回按钮位于同一处，驱动执行 `xdotool mousemove --sync` 超时，第二次点击未送达。驱动现在直接移动并沿用 Unity 的鼠标坐标和按键观测。原始宿主报告保存在 `DESKTOP-HOST-46287710405.json`。

ILVerify 10.0.12 用同一 R28 程序集和已有 Unity 引用，检查了旧静态报告警示的 97 个方法，名称过滤额外匹配了 1 个协程方法，共 98 个方法，全部通过。选定的程序集校验没有复现这些警示，玩法是否正确继续由实际运行验证。

[第三轮桌面回归 46324424671](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46324424671) 送达了两次返回点击和打开僵尸图鉴的点击。图鉴初始化报告 `NullReferenceException`，列表为零。早先 R28 Editor 证据显示，ZombieWindow 的六个引用在强制导入前为空，导入后均绑定到原始组件。

[第一关桌面试玩 46325401163](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46325401163) 从主菜单实际进入冒险 1-1，经鼠标选择并确认种子，完成 13 段对话，种下一株狙击豌豆。游戏运行 1,023 游戏秒后仍停在第 0 波。实测组件 `firstWaveTime` 和 `nextWaveTime` 为 0，原始 EnemyManager prefab 序列化的 `firstWaveTime` 是 6。关卡既未获胜也未进入结算。两次实测共用相同的 R28 游戏 DLL。

工程初始化在脚本迁移后同步重新导入这两个原始 prefab。[桌面重跑 46328632221](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46328632221) 显示了 24 个僵尸图鉴条目，并恢复首波 6 秒延迟。冒险 1-1 自动推进到第 10 波，鼠标瞄准消耗 9 层技能，记录了 26 次僵尸生命降低。最后有僵尸越过防线，原游戏判负。这次没有结算或存档进度增长，也没有记录表明那 26 次伤害全部来自植物。

[第三次试玩 46331082058](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46331082058) 增加了单位轨迹和技能瞄准对象记录。末波三只旗手同时出现，第三行旗手以 720 点生命到达左端，桌面为原版失败弹窗。之后的试玩策略改为预留末波技能，允许通过失败弹窗的「重新开始」重打一次。

[第四次试玩 46333268061](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46333268061) 清完了 10 波，场上僵尸归零，棋盘进入 `isFinished`。试玩等待自动结算直至上限。原版 PC 的胜利掉落路径调用 `CreateProject(2, 4, position)` 生成钱袋，随后由鼠标点击触发领取和结算。桌面驱动加入右键收起工具及左键点击钱袋。

[第五次试玩 46359658742](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46359658742) 确认钱袋已落地，Unity 收到 28 次坐标匹配的鼠标点击，仍未拾取。PC 原版 `MouseManager.Update` 在 `0x180321906` 将鼠标世界坐标的 Z 写为零。恢复版遗漏这一步，钱袋距离比较使用了相机平面的 Z。新候选 `a001a92d…f4477` 恢复这一处赋值，改动位于 `0x060001C2` 的原始方法槽内。

[第六次试玩 46362100046](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46362100046) 使用该候选清完 10 波。落地钱袋在画面左下角仅露出一小部分，试玩原先要求中心点可见，这次没有发出钱袋点击。后续使用 16:9 桌面 GameView，并依据游戏实际拾取半径点击可见部分。

[第七次试玩 46364860707](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46364860707) 清完 10 波、一次点击领取钱袋，观察到棋盘进入 `isWon`。拾取前实际鼠标世界坐标 Z 为 0。随后 `BoardManager.CreatSettlementScreen` 因已导入的预制体引用为空而中断。源资产保留 `BoardManager.settlementUIControllerPrefab` 到 `SettlementScreen` 组件的引用，初始化现在按依赖顺序重新导入两个资产，桌面测试在开打前检查该引用。

[桌面通关与读档验收 46368695446](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/46368695446) 使用候选 `a001a92d…f4477` 和提交 `4f68b46`。用系统鼠标完成冒险 1-1 选卡、对话、种植、8 次技能释放、10 波战斗和一次钱袋领取。Unity 显示「游戏胜利」和奖励，冒险进度从 1 升至 2，磁盘存档写入 2。全新 Editor 进程通过游戏正常启动读到相同进度。两段 Unity 进程均以 0 退出，运行报告均无异常。原始记录和结算截图保存在 `STARTUP-R28-DESKTOP-UI`。

此次桌面验收覆盖冒险 1-1。其他关卡、技能动画以及 iPad 触屏、Metal、安装和设备音频仍有各自的验证范围。

## 前次导出实情

Run [40800918671](https://github.com/lyiming710-cloud/GodsPVZ-iOS/actions/runs/40800918671) 在启动测试方法进入前，Unity 进程以 134 退出。原生栈位于 Mono 命名管道的 `ToFileDescriptor` 断言。没有启动报告、后续 Apple 构建或新 IPA。不能把它记为游戏方法失败，也没有证据称其根因已修复。

本轮不增加通用重试、防御性改写或新完整性门。遵照用户最新要求，完成的测试结果保存复用，后续集中实现功能，再进行一批直接相关的测试。

## 文件

- `CONTROLLED-RESULTS.json`：本轮已完成结果与证据边界。
- `SOURCE-INVENTORY.json`：110 个特殊功能入口的清单；未执行部分不算通过。
- `PHYSICAL-CONTROLS.json`：18 个类型合法错误变体的观测。
- `SPECIAL-SOURCES-AND-COMPLETED-OBSERVATIONS.zip`：源码、输入、24 组原版/CIL 阅读材料、完整受控结果、变体差分与日志。Windows 原生调用重放仍需要原工作区中的 PC 输入及元数据解析依赖。
- `UNITY-SPECIAL-PLAN.json`：真实 Unity 专项使用的原版技能输入。
- `PREVIOUS-EXPORT-40800918671.json` 与证据 ZIP：前次导出进程失败的实测记录。

完整编译、Apple/IPA、设备测试、正常关卡游玩和行为等价仍分别记录，不相互代替。

# Two Player Platform Capture · 双人平台抢点

两名玩家在同一张平台地图上争夺一枚金币。**角色在本地响应输入，抢点由独立服务器裁决。** 这款 Unity 2D 联机 Demo 在一台 Windows 电脑上就能运行一场完整比赛。

[快速运行](#快速运行) · [网络设计](#网络设计) · [联机验证](#联机验证) · [源码导读](#源码导读)

![Player 2 从右侧平台跳到左下角抢到金币，比分变为 0 比 1，新金币出现在木箱上](docs/media/capture.gif)

*双客户端联机实录，画面来自 Player 2。录制时由编辑器模拟移动和跳跃输入，角色碰撞、服务器计分和目标刷新均走游戏原有逻辑。*

| 比赛进行中 | 同一局的结算画面 |
| :---: | :---: |
| [![双人平台与当前目标位置](docs/media/match.png)](docs/media/match.png) | [![Player 2 以 1 分获胜，最终比分 0 比 1](docs/media/result.png)](docs/media/result.png) |

## 快速运行

### 使用 Windows 构建

1. 在 [Releases](https://github.com/Neeelura/Unity-Co-op_Mini-game/releases) 下载并完整解压同一版本的客户端和服务器。运行已构建的程序无需安装 Unity。
2. 确保本机 UDP 端口 `7777` 空闲。先运行 `Server/` 中的程序，再运行 `Client/` 中的程序两次。
3. 两个窗口分别显示 Player 1 和 Player 2 后，等待 3 秒倒计时。切换到要操作的窗口，按 **A / D** 左右移动，按 **W** 跳跃。

> 客户端和服务器默认通过 `127.0.0.1:7777` 通信。当前源码的运动包格式与 `v1.0` 不兼容，请勿混用两个版本。要复现本文的同步和重连行为，请从同一份源码构建两端。

### 从源码构建

使用 Unity Hub 打开仓库根目录，选择 **Unity 2022.3.62f3 LTS**。安装 Windows 构建支持和 Dedicated Server Build Support，等待依赖导入完成。网络依赖为 Netcode for GameObjects (NGO) `1.12.2` 和 Unity Transport `1.5.0`。

在 Build Settings 中确认 [GameScene](Assets/Scenes/GameScene.unity) 已勾选。分别构建 Windows Dedicated Server 和普通 Windows Player，输出到同一父目录的 `Server/` 与 `Client/`。以下示例假设两端可执行文件均命名为 `Two_Player_Platform_Capture.exe`。

在输出父目录打开 PowerShell，先执行第一行，待服务器启动后执行后两行。

```powershell
Start-Process .\Server\Two_Player_Platform_Capture.exe -ArgumentList '-batchmode -nographics -logFile server.log'
Start-Process .\Client\Two_Player_Platform_Capture.exe -ArgumentList '-clientKey=player1'
Start-Process .\Client\Two_Player_Platform_Capture.exe -ArgumentList '-clientKey=player2'
```

直接双击客户端会自动分配本机身份 `local1`、`local2`。排查重连时建议显式指定不同的 `clientKey`。Editor Play Mode 也可替代其中一个客户端，仍需先启动服务器。

## 比赛规则

- **抢点** · 同一时间最多有一枚金币。触碰得 1 分，服务器在 0.5 秒后从其他位置随机生成下一枚。
- **胜负** · 常规赛 90 秒，分数高者获胜。平分进入突然死亡，先在平局基础上再得 5 分者获胜。
- **重生** · 跌出地图后回到出生点，闪烁并锁定 3 秒。锁定期间不能移动或抢点。
- **重开** · 两人在线时，结算后任一玩家可点击 Restart。服务器开启新一局后，双方比分清零。

## 网络设计

```mermaid
flowchart LR
    A["客户端 1 · 本地物理"] -->|运动快照 / 抢点报告| S["Dedicated Server<br/>房间、目标、计时与胜负"]
    B["客户端 2 · 本地物理"] -->|运动快照 / 抢点报告| S
    S -->|玩家 2 的运动 / 比赛状态| A
    S -->|玩家 1 的运动 / 比赛状态| B
```

### 为什么自己操作的角色不等服务器回包？

平台跳跃需要及时响应按键。控制该角色的客户端（Owner）在 `Update` 缓存输入，在 `FixedUpdate` 驱动 `Rigidbody2D`，本地处理碰撞和重生。服务器只向另一名玩家转发运动状态，Owner 不会被延迟到达的旧位置拉回。

| 数据 | 同步方式 | 接收端处理 |
| --- | --- | --- |
| 序号、位置、朝向、重生标记 | 30 Hz，不可靠 RPC | 丢弃旧序号，按最新位置插值 |
| 抢点报告 | 触碰时发送可靠 ServerRpc | 校验归属、比赛、目标和序号，锁定后计分 |
| 阶段、移动许可、比分、时间、胜者 | 服务器写入 NetworkVariable | 客户端更新控制权限与界面 |

运动快照很快就会过期，丢失一帧可以等下一帧。远端关闭该角色的物理模拟，使用两个网络 Tick（约 67 ms）平滑位置变化。首帧、开始重生或位置差达到 2 个世界单位时直接对齐，避免角色从地图底部滑回出生点。

### 两人同时碰到金币，为什么只加一次分？

客户端报告 `matchId`、`targetId` 和递增的 `captureSequence`，分别用于识别本局、当前目标和本次请求。

1. [NetworkPlayer](Assets/Scripts/Network/NetworkPlayer.cs) 检查发送者与序号，[NetworkRoom](Assets/Scripts/Network/NetworkRoom.cs) 核对比赛 ID 和移动许可。
2. [TargetSpawner](Assets/Scripts/Gameplay/Target/TargetSpawner.cs) 接受首个匹配当前目标的有效报告，先清空目标引用，再移除网络对象。后续报告无法再次锁定同一枚金币。
3. [MatchController](Assets/Scripts/Gameplay/Match/MatchController.cs) 只在锁定成功后加分，判断是否结束比赛。

**方案取舍** · 服务器检查运动包的归属、递增序号和位置数值是否有限，不重算碰撞，也不验证角色是否真的触碰金币。按有效报告抵达顺序裁决简单直观，但网络延迟会影响竞争结果。当前没有延迟补偿或生产级反作弊。

### 重连后如何找回原来的玩家？

连接 ID 可能随重连改变。服务器用稳定的客户端身份查找预留槽位，同一身份不能同时占用两个槽位。

- 本地演示的传输层断线检测超时为 **5 秒**。比赛中确认断线后，服务器暂停计时并保留槽位 **60 秒**。
- 客户端每 **2 秒**重试。重新启动程序时复用原来的 `clientKey`，恢复原槽位和比分，经过 **3 秒**倒计时再开放移动。
- 预留超时仍未恢复，服务器判另一方获胜。身份标识只用于本机演示，不提供账号认证。

## 联机验证

以下是本地实跑记录。常规比赛使用独立服务器、一个 Windows 客户端和一个 Editor 客户端。断线与弱网场景使用独立构建。

| 场景 | 观察结果 |
| --- | --- |
| 同一目标重复上报两次，另补发旧目标 | 当前目标只加 1 分，旧目标不改变比分 |
| 玩家跌落 | 锁定时输入和物理模拟关闭，抢点请求被阻止，随后在出生点恢复 |
| 常规赛结束后重开 | 结算显示双方比分和胜者，下一局比赛 ID 更新，比分归零 |
| 重复身份连接 | 未占用另一个玩家槽位 |
| Player 2 强制退出后快速重启 | 服务器和另一客户端均观察到连接 ID 从 6 变为 10，仍对应 Player 2 |
| 单个客户端配置 100 ms 延迟、20 ms 抖动、5% 丢包 | 成功入房。该项只验证连接，未量化插值平滑度 |

强制结束进程时曾出现短暂的 Transport 套接字恢复警告。双端近同时触碰、突然死亡和断线满 60 秒判负仍待专项验证。

### 复现弱网入房

当前依赖版本的模拟管线仅在 **Unity Editor 或 Development Build** 中启用。构建时勾选 Development Build，在前面的启动步骤中用以下命令替换第二个客户端的启动命令。

```powershell
Start-Process .\Client\Two_Player_Platform_Capture.exe -ArgumentList '-clientKey=player2 -networkDelayMs=100 -networkJitterMs=20 -networkDropRate=5'
```

延迟范围为 0–2000 ms，抖动为 0–1000 ms，丢包率为 0–100%。服务器也接受相同参数。仅设置抖动不会启用模拟管线。

## 源码导读

| 想了解的问题 | 建议阅读顺序 |
| --- | --- |
| 按下跳跃键后，角色怎样起跳？ | [PlayerInputReader](Assets/Scripts/Gameplay/Player/PlayerInputReader.cs) → [PlayerController](Assets/Scripts/Gameplay/Player/PlayerController.cs) → [PlayerMovement](Assets/Scripts/Gameplay/Player/PlayerMovement.cs) |
| 另一名玩家怎样看到这次跳跃？ | [PlayerMotionState](Assets/Scripts/Network/PlayerMotionState.cs) → [NetworkPlayer](Assets/Scripts/Network/NetworkPlayer.cs) |
| 从触碰到加分，谁做最终决定？ | [Target](Assets/Scripts/Gameplay/Target/Target.cs) → [NetworkPlayer](Assets/Scripts/Network/NetworkPlayer.cs) → [NetworkRoom](Assets/Scripts/Network/NetworkRoom.cs) → [MatchController](Assets/Scripts/Gameplay/Match/MatchController.cs) → [TargetSpawner](Assets/Scripts/Gameplay/Target/TargetSpawner.cs) |
| 断线后谁负责重试和恢复？ | [NetworkBoot](Assets/Scripts/Network/NetworkBoot.cs) → [NetworkRoom](Assets/Scripts/Network/NetworkRoom.cs) → [RoomStatusPanel](Assets/Scripts/UI/RoomStatusPanel.cs) |
| 客户端如何显示比赛结果？ | [TopHUDPanel](Assets/Scripts/UI/TopHUDPanel.cs) → [ResultPanel](Assets/Scripts/UI/ResultPanel.cs) |

# Two Player Platform Capture · 双人平台抢点

两名玩家在平台间跳跃，争抢地图上的金币。每枚金币值 1 分，常规赛限时 90 秒。时间一到，得分高的玩家获胜。

这个 Unity 2D Demo 把移动和计分分开处理。为了让角色在玩家按下跳跃键时及时起跳，客户端在本地处理移动和碰撞。两人同时碰到金币时，独立服务器决定这一分归谁，再把比分发给双方。

[快速运行](#快速运行) · [网络设计](#网络设计) · [联机验证](#联机验证) · [源码导读](#源码导读)

![Player 2 从右侧平台跳到左下角抢到金币，比分变为 0 比 1，新金币出现在木箱上](docs/media/capture.gif)

这段录像来自 Player 2 的窗口。录制时，Unity 编辑器模拟了移动和跳跃输入。角色碰到左下角的金币后，服务器给 Player 2 加了 1 分，下一枚金币随后出现在左侧的木箱上。

| 比赛进行中 | 同一局的结算画面 |
| :---: | :---: |
| [![双人平台与当前目标位置](docs/media/match.png)](docs/media/match.png) | [![Player 2 以 1 分获胜，最终比分 0 比 1](docs/media/result.png)](docs/media/result.png) |

## 比赛规则

地图上每次只出现一枚金币。玩家抢到金币后，服务器会等 0.5 秒，再从其他刷新点中随机选一个放置下一枚金币。玩家如果跌出地图，就会回到出生点。角色会闪烁 3 秒，期间无法移动或抢点。

如果常规赛结束时双方平分，比赛就进入突然死亡阶段。双方保留原有比分，谁先再得 5 分谁就获胜。比如双方打成 8 比 8，先拿到 13 分的玩家就赢了。

只要两名玩家都还在线，任意一方都可以在结算界面点击 **Restart**。服务器开启新一局后，双方的比分会一起清零。

## 快速运行

### 在一台 Windows 电脑上试玩

1. 从 [Releases](https://github.com/Neeelura/Unity-Co-op_Mini-game/releases) 下载并完整解压同一版本的服务器和客户端。直接试玩无需安装 Unity。
2. 先启动 `Server/` 里的程序。服务器没有游戏窗口，默认监听 `127.0.0.1:7777`。请确认其他程序没有占用这个 UDP 端口。
3. 将 `Client/` 里的程序打开两次。两个窗口分别显示 Player 1 和 Player 2 后，比赛会在 3 秒倒计时结束时开始。

键盘只控制当前选中的窗口。用 **A / D** 左右移动，按 **W** 跳跃。一个人试玩时，可以切换窗口，看看另一名玩家收到的位置和比分。

> 当前源码和 `v1.0` 使用的运动包格式不同。要复现下文的联机行为，请用同一份源码构建服务器和客户端。

### 从源码构建

项目使用 Unity `2022.3.62f3 LTS`、Netcode for GameObjects（NGO）`1.12.2` 和 Unity Transport `1.5.0`。

1. 在 Unity Hub 中为对应版本的编辑器安装 Windows 构建支持和 Dedicated Server Build Support，然后打开仓库根目录。
2. 等 Unity 导入依赖后，打开 [GameScene](Assets/Scenes/GameScene.unity)，确认 Build Settings 中已勾选该场景。
3. 分别构建 Windows Dedicated Server 和 Windows Player。把两份构建放在同一目录下的 `Server/` 和 `Client/` 子目录中。

下面的命令假设两个程序都叫 `Two_Player_Platform_Capture.exe`。在包含这两个子目录的文件夹里打开 PowerShell，先执行第一行。等服务器启动后，再执行后两行。

```powershell
Start-Process .\Server\Two_Player_Platform_Capture.exe -ArgumentList '-batchmode -nographics -logFile server.log'
Start-Process .\Client\Two_Player_Platform_Capture.exe -ArgumentList '-clientKey=player1'
Start-Process .\Client\Two_Player_Platform_Capture.exe -ArgumentList '-clientKey=player2'
```

双击启动时，两个客户端会自动取得 `local1` 和 `local2` 两个本机身份。上面的命令给每个客户端指定了固定的 `clientKey`，这样测试重连时就能明确指定要恢复的身份。

在编辑器里调试时，可以用 Play Mode 代替其中一个客户端。启动顺序不变，仍然先开服务器。

## 网络设计

```mermaid
flowchart LR
    A["客户端 1 · 本地物理"] -->|运动快照 / 抢点报告| S["Dedicated Server<br/>房间、目标、计时与胜负"]
    B["客户端 2 · 本地物理"] -->|运动快照 / 抢点报告| S
    S -->|玩家 2 的运动 / 比赛状态| A
    S -->|玩家 1 的运动 / 比赛状态| B
```

### 本地起跳与远端插值

假设玩家在平台边缘按下 W。如果客户端要等服务器确认这次跳跃，玩家就会感受到一次网络往返的延迟。因此，控制角色的客户端（Owner）直接在本地模拟运动。

Unity 的渲染帧和物理帧并不总是一一对应。为了让两次物理更新之间的短按也能生效，`PlayerInputReader` 在 `Update` 里记下按键变化。`PlayerController` 在下一次 `FixedUpdate` 中读取这些输入，检查角色是否着地，再更新 `Rigidbody2D` 的速度。

Owner 每秒发送 30 次运动快照，每份快照都带有序号、位置、朝向和重生标记。服务器检查发送者是否拥有这个角色、序号是否递增，以及坐标是否为有限数值。通过检查后，服务器只把快照转发给另一名玩家。

较新的位置可以直接替代旧位置，所以运动快照使用不可靠 RPC。即使中途丢了一个包，接收方也能继续处理下一份快照。迟到的旧包会被丢弃，角色就不会因为包的到达顺序颠倒而退回之前的位置。

远端客户端关闭这个角色的物理模拟，在两个网络 Tick（约 67 毫秒）内向收到的位置做线性插值。角色重生时，如果也这样处理，另一名玩家就会看到角色从地图底部滑回出生点。因此，远端在重生开始时会直接把角色放到新位置。首次收到快照或位置差达到 2 个世界单位时，远端也会直接对齐。

### 同一枚金币只计一次分

两名玩家可能在各自的画面里都碰到了金币。此时，两个客户端都会通过可靠的 `ServerRpc` 报告这次触碰。服务器按收到报告的顺序处理，**谁的报告先通过检查，谁就得分**。

服务器通过报告中的三个字段判断这次触碰是否仍然有效。

| 字段 | 服务器要排除的情况 |
| --- | --- |
| `matchId` | 新一局已经开始，上一局的报告才到达 |
| `targetId` | 当前金币已经被抢走，另一名玩家仍在上报同一枚金币 |
| `captureSequence` | 同一名玩家重复发送报告，或较早的报告晚于新报告到达 |

服务器确认玩家身份和比赛阶段后，`MatchController` 会请求 `TargetSpawner` 锁定金币。锁定成功时，`TargetSpawner` 先清空当前金币的引用，再移除网络对象。即使第二份报告紧接着到达，它也找不到可以再次锁定的金币。

只有锁定成功，`MatchController` 才会加分。服务器通过 `NetworkVariable` 同步比分、剩余时间、比赛阶段、移动许可和胜者，两个客户端根据这些状态更新界面。

这套方案有两个限制。服务器信任客户端的碰撞检测结果，因此无法独立确认玩家是否真的碰到了金币。另外，服务器没有做延迟补偿。两人几乎同时触碰时，网络延迟较低的一方可能占优势。

### 断线后恢复玩家身份和比分

一次重连测试中，Player 2 的连接 ID 从 6 变成了 10。这时，服务器需要靠 `clientKey` 找回原来的玩家槽位。同一个身份不能同时占用两个槽位。

本地演示把传输层的断线检测超时设为 5 秒。服务器确认玩家断线后，才会暂停比赛计时，并为这名玩家保留槽位 60 秒。

客户端每 2 秒尝试重连一次。如果整个进程已经退出，重新启动时需要沿用原来的 `clientKey`。重连成功后，玩家回到出生点，双方保留断线前的比分。经过 3 秒倒计时，比赛继续。如果预留时间用完，服务器就判另一名玩家获胜。

`clientKey` 只用于本机演示中区分两个客户端，不能用来验证账号身份。

## 联机验证

常规比赛测试中，我在同一台电脑上启动了独立服务器，分别在 Windows 客户端和 Unity 编辑器里操作两名玩家。测试断线和弱网时，我把两个客户端都换成了独立构建。

| 测试操作 | 实际结果 |
| --- | --- |
| 对同一枚金币连续上报两次，再补发上一枚金币的报告 | 当前金币只计了 1 分，旧报告没有改变比分 |
| 让角色跌出地图，在重生期间尝试抢点 | 客户端暂停了输入和物理模拟，也没有发出抢点请求。锁定结束后，角色可以正常移动 |
| 等常规赛结束，再点击 Restart | 结算界面显示双方比分和胜者。新一局的比赛 ID 发生变化，比分归零 |
| 用已在线的身份再启动一个客户端 | 服务器拒绝了重复连接，另一名玩家仍能加入 |
| 强制关闭 Player 2 后用原身份快速重启 | 服务器和另一名客户端都将新连接识别为 Player 2 |
| 给一个客户端设置 100 ms 延迟、20 ms 抖动和 5% 丢包率 | 该客户端成功加入房间。这次测试只确认了连接情况，没有测量运动的平滑程度 |

强制关闭客户端时，Unity Transport 曾短暂提示正在恢复套接字。最后一次复测中，玩家成功回到了原来的槽位。

重复发送报告的测试只涉及一名玩家。我还没有单独验证两名玩家近乎同时触碰金币的情况。突然死亡和断线满 60 秒后的判负流程也有待实测。

### 复现弱网测试

项目所用版本的 Unity Transport 只在编辑器和开发构建中启用网络模拟。构建客户端时，先在 Build Settings 中勾选 **Development Build**。然后按前面的步骤启动服务器和第一个客户端，用下面的命令启动第二个客户端。

```powershell
Start-Process .\Client\Two_Player_Platform_Capture.exe -ArgumentList '-clientKey=player2 -networkDelayMs=100 -networkJitterMs=20 -networkDropRate=5'
```

服务器也接受这组参数。延迟可设为 0–2000 毫秒，抖动可设为 0–1000 毫秒，丢包率可设为 0–100%。如果只设置抖动，模拟功能不会启动。

## 源码导读

| 功能 | 相关脚本 |
| --- | --- |
| 输入与跳跃 | [PlayerInputReader](Assets/Scripts/Gameplay/Player/PlayerInputReader.cs) → [PlayerController](Assets/Scripts/Gameplay/Player/PlayerController.cs) → [PlayerMovement](Assets/Scripts/Gameplay/Player/PlayerMovement.cs) |
| 运动同步与插值 | [PlayerMotionState](Assets/Scripts/Network/PlayerMotionState.cs) → [NetworkPlayer](Assets/Scripts/Network/NetworkPlayer.cs) |
| 抢点与计分 | [Target](Assets/Scripts/Gameplay/Target/Target.cs) → [NetworkPlayer](Assets/Scripts/Network/NetworkPlayer.cs) → [NetworkRoom](Assets/Scripts/Network/NetworkRoom.cs) → [MatchController](Assets/Scripts/Gameplay/Match/MatchController.cs) → [TargetSpawner](Assets/Scripts/Gameplay/Target/TargetSpawner.cs) |
| 断线重连 | [NetworkBoot](Assets/Scripts/Network/NetworkBoot.cs) → [NetworkRoom](Assets/Scripts/Network/NetworkRoom.cs) → [RoomStatusPanel](Assets/Scripts/UI/RoomStatusPanel.cs) |
| 比分与结算 | [TopHUDPanel](Assets/Scripts/UI/TopHUDPanel.cs) → [ResultPanel](Assets/Scripts/UI/ResultPanel.cs) |

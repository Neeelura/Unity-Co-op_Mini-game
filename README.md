# Two Player Platform Capture

一个用于展示 Unity 网络开发能力的 2D 双人平台抢点 Demo。

项目采用“一个本地无界面 Dedicated Server + 两个客户端”的运行方式，重点展示客户端权威移动、服务器消息中继、远端插值、服务器权威比赛裁决，以及断线重连流程。

> 项目状态：核心功能已完成，并通过本地 Dedicated Server + 双客户端人工验收。

## 核心玩法

- 两名玩家在同一张静态平台地图中移动和跳跃，争夺随机生成的目标点。
- 每次触碰目标获得 1 分，同一时间只存在一个目标。
- 单局持续 90 秒，时间结束时分数更高的玩家获胜。
- 分数相同时进入突然死亡，率先再获得 5 分的玩家获胜。
- 玩家掉出地图后会回到出生点，锁定并闪烁 3 秒；锁定期间不能移动或抢点。
- 两名玩家近同时触碰目标时，以服务器收到首个有效捕获报告的顺序决定得分者。
- 本地演示的传输层断线检测超时为 5 秒。服务器确认比赛中断线后暂停比赛并保留槽位 60 秒。客户端每 2 秒重试，使用原身份恢复比赛，预留超时则判另一方获胜。

## 网络架构

```mermaid
flowchart LR
    C1[Client 1<br/>Owner 移动与重生] -->|30 Hz 运动状态<br/>捕获报告| S[Dedicated Server<br/>房间与比赛裁决]
    C2[Client 2<br/>Owner 移动与重生] -->|30 Hz 运动状态<br/>捕获报告| S
    S -->|远端运动状态<br/>比赛状态与结果| C1
    S -->|远端运动状态<br/>比赛状态与结果| C2
```

移动采用客户端权威方案：

- Owner 客户端本地运行输入、`Rigidbody2D`、平台碰撞和重生，保证操作即时响应。
- Owner 以 30 Hz 上报位置、朝向和重生状态。运动包已移除未使用的速度字段，客户端与服务器应使用同一版本构建。
- 服务器检查发送者、递增序号和有限数值后，将状态转发给另一个客户端。
- 远端客户端关闭该玩家的物理模拟，并对收到的运动状态进行插值；首次状态、重生和大位移会直接 Snap。

比赛结果仍由服务器权威管理：

- 目标生成与销毁；
- 捕获报告的接收顺序和单次结算；
- 比分、90 秒计时和突然死亡；
- 比赛阶段、移动许可和最终胜者；
- 断线暂停、槽位保留和重连恢复。

## 技术栈

| 技术 | 版本 / 用途 |
| --- | --- |
| Unity | `2022.3.62f3 LTS` |
| C# | 游戏逻辑与网络逻辑 |
| Netcode for GameObjects | `1.12.2`，对象生成、RPC 与 NetworkVariable |
| Unity Transport | `1.5.0`，本地客户端与服务器通信 |
| Unity Physics 2D | Owner 本地角色运动与平台碰撞 |
| Unity UI | 连接状态、比分、计时和结算界面 |
| Unity MCP | 开发期间的场景、Prefab、Console 与编译检查 |

## 运行要求

- Windows 10/11；
- Unity Hub；
- Unity Editor `2022.3.62f3`；
- 对应版本的 Windows Build Support 和 Dedicated Server Build Support；
- 本机端口 `7777` 未被其他程序占用。

## 下载与运行

游戏固定使用本机地址 `127.0.0.1:7777`。无论采用下面哪种方式，都需要同时运行一个 Dedicated Server 和两个 Client。

### 方法一：下载 Release 构建（推荐）

1. 打开仓库的[Releases](https://github.com/Neeelura/Unity-Co-op_Mini-game/releases)页面，下载最新版本的 Two_Player_Platform_Capture `.7z` 压缩包。
2. 使用 7-Zip 等工具完整解压压缩包，不要直接在压缩包内运行程序。
3. 确认解压目录中同时包含 `Server/` 和 `Client/`。
4. 按下方“启动顺序”依次运行服务器和两个客户端。

### 方法二：通过 Unity Editor 构建

1. 克隆仓库，并使用 Unity Hub 打开包含 `Assets/`、`Packages/` 和 `ProjectSettings/` 的仓库根目录。
2. 使用 Unity `2022.3.62f3` 打开项目，等待资源导入和脚本编译完成。
3. 打开 `Assets/Scenes/GameScene.unity`，确认该场景已经加入 Build Settings。
4. 创建一个空的构建输出目录，例如 `Two_Player_Platform_Capture_Windows/`。
5. 在 Build Settings 中构建 Windows Dedicated Server，将程序输出到该目录下的 `Server/`。
6. 切换回普通 Windows Client 构建，将程序输出到同一目录下的 `Client/`。
7. 按下方“启动顺序”运行构建结果。

Release 解压后或 Editor 构建完成后的目录结构应为：

```text
Two_Player_Platform_Capture_Windows/
├─ Client/
│  └─ Two_Player_Platform_Capture.exe
└─ Server/
   └─ Two_Player_Platform_Capture.exe
```

### 启动顺序

1. 运行 `Server/Two_Player_Platform_Capture.exe`，启动无界面 Dedicated Server。
2. 运行 `Client/Two_Player_Platform_Capture.exe` 两次，打开两个独立客户端进程。
3. 两个客户端连接成功后会自动取得 Player 1 和 Player 2 槽位，并进入 3 秒开局倒计时。

直接启动时，两个客户端会自动使用 `local1` 和 `local2` 身份。关闭其中一个客户端并在 60 秒内重新启动后，它会恢复原来的玩家槽位和比赛进度。

需要明确指定客户端身份或查看服务器日志时，可以在解压或构建输出目录中分别打开三个 PowerShell 窗口：

```powershell
# Dedicated Server
.\Server\Two_Player_Platform_Capture.exe -batchmode -nographics

# Player 1 Client
.\Client\Two_Player_Platform_Capture.exe -clientKey=player1

# Player 2 Client
.\Client\Two_Player_Platform_Capture.exe -clientKey=player2
```

两个客户端应使用不同且稳定的 `clientKey`。Unity Editor 的 Play Mode 默认作为客户端启动，因此在 Editor 中联机调试时也需要先运行 Dedicated Server。

## 操作方式

| 操作 | 按键 |
| --- | --- |
| 向左移动 | `A` |
| 向右移动 | `D` |
| 跳跃 | `W` |

每个客户端只接收其自身窗口中的键盘输入。

## 网络环境模拟

Server 和 Client 均支持通过命令行参数模拟延迟、抖动和丢包：

| 参数 | 范围 | 说明 |
| --- | ---: | --- |
| `-networkDelayMs=<value>` | `0-2000` | 延迟，单位为毫秒 |
| `-networkJitterMs=<value>` | `0-1000` | 抖动，单位为毫秒 |
| `-networkDropRate=<value>` | `0-100` | 丢包率百分比 |

示例：

```powershell
..\Client\Two_Player_Platform_Capture.exe `
  -clientKey=player1 `
  -networkDelayMs=100 `
  -networkJitterMs=20 `
  -networkDropRate=5
```

## 主要代码目录

```text
Assets/Scripts/
├─ Network/              连接启动、房间状态、玩家槽位与网络消息
├─ UI/                   房间状态、HUD 和结算界面
└─ Gameplay/
   ├─ Match/             比赛阶段、计时、计分和胜负
   ├─ Player/            输入、运动、重生与远端表现
   └─ Target/            目标生成、捕获和网络生命周期
```

主要入口：

- `NetworkBoot`：配置 `127.0.0.1:7777`，根据构建类型启动 Server 或 Client，并处理客户端重连。
- `NetworkRoom`：服务器连接审批、Player 1/Player 2 槽位、比赛状态复制与重连预留。
- `NetworkPlayer`：Owner 运动状态上报、服务器转发、远端插值和捕获报告。
- `MatchController`：服务器权威比赛阶段、计时、比分、突然死亡和胜负。
- `TargetSpawner`：服务器权威目标生成、锁定、结算和重新生成。

## 项目范围

这是一个聚焦网络开发能力的小型 Demo，当前不包含账号、在线匹配、排行榜、多房间、战斗、移动平台、热更新或生产级反作弊系统。项目刻意保持较小规模，使客户端与服务器的职责边界、同步策略和异常流程更容易阅读与演示。

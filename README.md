# LunaClient

Unity 客户端，对接 [LunaServer](https://github.com/madongxin/LunaServer) Gateway（TCP + protobuf）。只连外网 Gateway，不直连 brpc / GameLogic / Redis / MySQL。

基于 Unity FPS Microgame 扩展，产品名 `LunaClient`。协议与门禁以服务端 `proto/game.proto` 为唯一事实源，客户端通过导入脚本同步，禁止手改生成物。

## 能力概览

- 握手 Hello → 注册 / 登录 / 登出 / 重连 / 顶号
- 进图、权威属性、移动、AOI（可选速度外推 `aoiExtrapolate`）
- 邮件、好友、分线 / 排队 / 传送门相关协议
- 心跳、RTT、Push ACK、世界快照恢复
- 双客户端 E2E、EditMode / PlayMode 测试
- 负载压测 Bot 与报表导出（`Assets/GameMesh/Runtime/LoadTest`）

## 环境

| 项 | 版本 |
|----|------|
| Unity | 2022.3.62f3c1 |
| protoc | 25.3 |
| Google.Protobuf | 3.25.3 |
| 协议 | `protocol_version` 1（钉死在 `Tools/GameMesh/versions.json`） |

服务端仓库：https://github.com/madongxin/LunaServer

## 快速开始

1. 用 Unity Hub 打开本仓库（Editor `2022.3.62f3c1`）。
2. Play `IntroMenu` 或已进 Build Settings 的场景；`GameMeshClient` 会自动创建。
3. 左侧 IMGUI：填 Gateway 地址、注册/登录后进 `MainScene`。
4. `Tab` / `F1` 解锁鼠标。联调模式默认禁用 Sprint。

命令行示例：

```text
-gamemeshHost 124.222.244.169
-gamemeshPort 8083
-gamemeshDevice device-a
-gamemeshPassword <not stored>
-gamemeshName Alice
-gamemeshAutoScenario presence-move-logout
-gamemeshRole a
-gamemeshResultDir <dir>
```

## 同步服务端协议

服务端改 `proto/game.proto` 并导出后，在本仓库执行：

```powershell
.\Tools\GameMesh\import_server_contract.ps1 -Source <LunaServer根目录或导出目录>
.\Tools\GameMesh\check_protocol_contract.ps1 <同上>
```

Linux / macOS 用对应 `.sh`。导入会更新：

- `Assets/GameMesh/Protocol/Schema/game.proto`
- `Assets/GameMesh/Protocol/Generated/Game.cs`
- `Assets/GameMesh/Protocol/protocol_manifest.json`

两端 `schema_sha256` 必须一致再联调。进图还要求地图 template `1001` 的 hash 与本地 `maps/1001.grid.json.sha256` 一致。

## 测试与打包

```powershell
$env:UNITY_PATH="C:\Program Files\Unity\Hub\Editor\2022.3.62f3c1\Editor\Unity.exe"
.\Tools\GameMesh\run_editmode_tests.ps1
.\Tools\GameMesh\run_playmode_tests.ps1
.\Tools\GameMesh\build_integration_client.ps1
# 需 live Gateway：
$env:GAMEMESH_E2E_GATEWAY=1
.\Tools\GameMesh\run_two_clients_e2e.ps1
```

离线交付包：`Tools/GameMesh/export_client_ready_pack.ps1`（产物在 `Builds/luna-pack/`，不入库）。

## 仓库结构（要点）

```text
Assets/GameMesh/     运行时客户端、协议、AOI、LoadTest、UI
Tools/GameMesh/      协议导入、门禁、E2E、打包脚本
maps/                地图 grid 与 SHA-256
docs/                联调说明、验收与设计笔记
```

更多联调细节见 [docs/GameMesh_Unity_Integration.md](docs/GameMesh_Unity_Integration.md)。服务端如何挂本仓库做门禁见 [docs/GameMesh_Server_LUNA_REPO_Usage.md](docs/GameMesh_Server_LUNA_REPO_Usage.md)。

## 约定

- 密码不写 PlayerPrefs / 日志 / 结果 JSON / Git。
- 不要手改 `Game.cs`；缺类型应让导入脚本失败，而不是绕过校验。
- 未提供 live Gateway 时 E2E 返回 `NOT RUN`（退出码 2），不能当成 PASS。

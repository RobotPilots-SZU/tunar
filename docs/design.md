# Tunar 设计文档

## 1. 目标与设计哲学

`Tunar` 是面向 `rp-proto` Tuning 模块（`robotpilots.proto.tuning`）的跨平台调参上位机。遵循 [README.md](/README.md) 的极简原则：

- 只做：**实例属性遍历与可视化读写、实时波形、界面配置（预设）导入导出与撤销重做、CSV 导出**。
- **多窗口**直接交给操作系统窗口管理器，不手写停靠/拖拽面板系统。
- 不做插件系统，扩展直接修改源码。
- 数据分析交给导出的 CSV 与专业工具。

---

## 2. 技术栈与关键选型

| 领域 | 选型 | 理由与约束 |
| :--- | :--- | :--- |
| **UI 框架** | Avalonia | 跨平台桌面 UI，原生支持 Compiled Bindings 与 NativeAOT |
| **运行时 / 语言** | .NET 11 / C# 15 | 现代语言特性与 AOT 支持 |
| **依赖注入** | Jab | 编译期 Source Generator DI，零反射，完全兼容 NativeAOT（不使用 MSDI） |
| **响应式框架** | cysharp/R3 + `R3Extensions.Avalonia` | 高性能无锁/低分配响应式管道，统一 Service 数据流与 ViewModel 绑定 |
| **波形图库** | ScottPlot 5 (`ScottPlot.Avalonia`) | 专为高频实时流设计的 `DataLogger` / `SignalXY`，命令式 API 规避 LiveCharts2 在 NativeAOT 下的反射/裁剪风险 |
| **Protobuf 生成** | `Grpc.Tools`（NuGet） | 通过 MSBuild `<Protobuf>` 直接从 `$(RpProtoDir)` 生成 C# 代码，无需外部脚本，Linux/macOS/Windows CI 一致 |
| **工具链与协议管理** | Nix + Flake Parts | 统一管理 SDK 与 `rp-proto`（无 git submodule） |
| **协议分支** | `rp-proto` `feat/tuning` | 开发测试期间跟踪 `feat/tuning`，合入主线后切回主分支 |
| **默认连接端点** | TCP `127.0.0.1:19002` | 对接 RTT-TCP 桥接，跨平台且无需在 NativeAOT 中绑定平台原生调试器 DLL |
| **发布形态** | NativeAOT | 支持 Linux / macOS / Windows（Linux/macOS 走 Nix，Windows 走原生 runner） |

---

## 3. UI 资源化原则

**颜色、主题、文本等所有视觉与文案资产必须资源化**，禁止在 XAML 或 View 代码中硬编码字面量：

- **颜色与主题**：集中在 `src/Tunar.App/Resources/Themes/`（使用 Avalonia `ResourceDictionary` + `ThemeDictionaries` 区分 `Light` / `Dark` / `Default`），定义语义化 Token（如 `Brush.Surface.Base`、`Brush.Surface.Panel`、`Brush.Text.Primary`、`Brush.Status.Connected`、`Brush.Status.Error`、`Color.Stream.Palette.*`）。
- **文本与本地化**：集中在 `src/Tunar.App/Resources/Strings/`（使用 Avalonia `ResourceDictionary` 字符串资源键或 `.resx` + 强类型访问器，保持 AOT 安全、零反射），覆盖所有按钮、标签、占位符、状态提示、错误消息与对话框文案。
- **尺寸与样式**：圆角、间距、字号、控件基础样式集中在 `Resources/Styles/`，保证 View 层只负责结构与绑定。

### 依赖方向图

```mermaid
flowchart TB
    RpProto["rp-proto (Flake Input: feat/tuning)<br/>经 Grpc.Tools 生成 C#"]
    Proto["Tunar.Protocol<br/>(Protobuf + Frame/CRC16 + TcpTransport)"]
    Core["Tunar.Core<br/>(Domain Models + TuningService + CSV + Preset/Undo)"]
    VMAbs["Tunar.ViewModels.Abstractions<br/>(纯接口 + R3 契约)"]
    VMImpl["Tunar.ViewModels (并行 A)<br/>(真实实现 + Jab Module)"]
    VMDesign["Tunar.ViewModels.Design (并行 B)<br/>(Mock 数据与波形)"]
    App["Tunar.App (并行 B)<br/>(Avalonia Views + 资源化 + ScottPlot 5 + Jab Root)"]

    RpProto --> Proto
    Proto --> Core
    Core --> VMAbs
    VMAbs --> VMImpl
    VMAbs --> VMDesign
    Core --> VMImpl
    VMImpl --> App
    VMDesign --> App
```

### 各程序集职责边界

1. **`Tunar.Protocol`**（零 UI 依赖）
   - 使用 `Grpc.Tools` 的 MSBuild `<Protobuf Include="$(RpProtoDir)/proto/robotpilots/proto/tuning/tuning.proto" ProtoRoot="$(RpProtoDir)/proto" GrpcServices="None" />` 生成强类型 C# 消息。
   - `Crc16Mcrf4xx`：对齐固件 `algo` 库的查表反射版 **CRC-16/MCRF4XX**（`init=0xFFFF`、反射多项式 `0x8408`、`xorout=0x0000`），覆盖 `LEN(2B LE) + PAYLOAD`。
   - `FrameCodec`：`SOF(0x52, 0x50) + LEN(uint16 LE) + PAYLOAD + CRC16(uint16 LE)` 流式编解码，支持粘包、拆包、载荷内嵌 `0x52 0x50`、CRC 错误重同步与超长帧拒绝。
   - `ITransport` / `TcpTransport`：异步全双工 TCP 字节流封装，默认端点 `127.0.0.1:19002`。

2. **`Tunar.Core`**（零 UI 依赖）
   - 强类型 Domain 模型：`PropertyType`、`PropertyValue`、`PropertyRef`、`InstanceDescriptor`、`PropertyDescriptor`、`StreamConfig`、`StreamSample`、`StreamStats`、`ConnectionState`。
   - `ITuningService` / `TuningService`：
     - `request_id` 并发请求-响应匹配、超时与断线清理；
     - `Hello` 握手、`ListInstances`/`ListProperties` 自动分页发现、`GetProperty`/`SetProperty`（协议无 `applied_value`，支持由上层按需回读）；
     - 独立数据通路控制：`SetStream`、`RemoveStream`、`ClearStreams`、`SetStreamingEnabled`、`ListStreams`；
     - 基于 `R3` 暴露 `ConnectionState`、`Observable<StreamSample>` 以及按 `stream_id` 独立统计 `seq` 跳变丢帧率的 `GetStreamStats(uint streamId)`。
   - `ICsvExportService`：将录制样本导出为 CSV。
   - `IPresetService` & 撤销重做栈：基于 `System.Text.Json` Source Generator（AOT 安全）实现预设导入导出与属性修改 Undo/Redo。

3. **`Tunar.ViewModels.Abstractions`**（并行开发的稳定契约）
   - 定义 `IConnectionViewModel`、`IPropertyItemViewModel`、`InstanceViewModel`、`IMainViewModel`、`IPropertyWindowViewModel`、`IMappingEditorViewModel`、`IWaveformWindowViewModel`。
   - 仅暴露 `R3` 的 `BindableReactiveProperty<T>`、`IReadOnlyBindableReactiveProperty<T>`、`ReactiveCommand<T>` 与 `ImmutableArray<T>`。

4. **`Tunar.ViewModels`（并行轨道 A）**
   - 权威状态与信号总线：`TuningWorkspaceService`（单例具体类），集中持有 `activeStreams`、`WaveformWindows`、`IsStreamingEnabled` 及模板/别名/绑定（`InstanceTemplate`、`PropertyMapping`、`InstanceAliases`），并通过 R3 `Subject`/`Observable` 派发 VM 间信号。
   - `IMainViewModel` 为单例，其余窗口/子 ViewModel 通过 Jab `Transient` 与 `Func<T>` 工厂按需创建。
   - 配套 `Tunar.ViewModels.Tests`，通过 Fake `ITuningService` 完成无 UI 单元测试。

5. **`Tunar.ViewModels.Design` & `Tunar.App`（并行轨道 B）**
   - `Tunar.ViewModels.Design`：提供与固件 `samples/tuning`（`WaveGenerator`：`type`/`freq`/`amp`/`offset`/`enable`/`out`）一致的设计时假数据与模拟波形流，支持无硬件预览和调试。
   - `Tunar.App`：
     - **全部颜色、主题、文本资源化**（XAML 用 `Strings.axaml`，C# 用强类型 `Strings.resx`）；
     - 所有 XAML 强制 `x:DataType` 指向 `Tunar.ViewModels.Abstractions` 接口（Compiled Bindings），窗口使用 Avalonia 双构造函数 + `<Design.DataContext>`；
     - 入口通过 Jab `[ServiceProvider]` 生成零反射 DI 容器（支持 `--design` 启动参数切换设计时 ViewModel）；
     - **窗口职责拆分**：
       - **`MainWindow`**（控制台 / 调度入口）：连接/断开与设备能力显示、全局上报总开关、预设导入/导出（含 `WaveformWindowConfig`、`InstanceTemplate`、别名与绑定），呼出 `PropertyWindow` 与新建/聚焦/移除多个 `WaveformWindow`。
       - **`PropertyWindow`**（低频遍历与监视配置）：可折叠 `Expander` 展示实例与属性（`DataGrid`）、单次 `Read`/`Write` + Undo/Redo、`Enum8` 文本/数字双模 `AutoCompleteBox` 编辑、勾选参与上报的字段、配置各自 `period_ms` 及目标 `WaveformWindow`（`AutoCompleteBox` 绑定窗口 ID 列表），并支持按实例导入/导出 `InstanceTemplate` 与呼出映射编辑器。
       - **`MappingEditorWindow`**（轻量弹窗）：按实例编辑模板名、实例别名、属性别名及 `Enum8` 键值映射（`byte=label`）。
       - **`WaveformWindow`**（可多开，配置驱动）：由 `WaveformWindowConfig(Id, Title, StreamIds)` 唯一标识，只订阅和渲染归属自身的通路数据（薄封装 `ScottPlot.Avalonia` `AvaPlot`），支持单路统计、暂停/清空/录制/CSV 导出，交给操作系统窗口管理器平铺显示。

---

## 5. Nix 与 CI 策略

- **无 git submodule**：`flake.nix` 通过 `inputs.rp-proto` 锁定 `github:RobotPilots-SZU/rp-proto/feat/tuning`（`flake = false`），后续合入主线只需切换分支并更新 `flake.lock`。
- **工具链管理**：通过 `nix/shells.nix` 统一提供 `.NET 11` SDK（若 `nixos-unstable` 尚未合入 `dotnet-sdk_11`，则在 `nix/dotnet.nix` 使用官方 release tarball 固定 hash 封装）。
- **Protobuf 生成一致化**：Nix `devShell` 与 `buildDotnetModule` 通过 `RP_PROTO_DIR` 指向 `inputs.rp-proto`；MSBuild 调用 NuGet 的 `Grpc.Tools` 完成代码生成。Windows CI 直接拉取对应 commit 的 `rp-proto` 并设置 `RP_PROTO_DIR` 即可，无需额外 shell 脚本。
- **跨平台 NativeAOT CI**：
  - `x86_64-linux` / `aarch64-linux` / `aarch64-darwin` / `x86_64-darwin`：优先在对应平台 runner 上执行 `nix flake check` 与 `nix build`。
  - `win-x64`（及可选 `win-arm64`）：NativeAOT 无法跨 OS 交叉编译，使用 GitHub Actions `windows-latest` 执行 `dotnet test` 与 `dotnet publish -c Release -r win-x64`。

---

## 6. 阶段划分与审批门禁

> **门禁规则**：每完成一个阶段后必须停下来，向你汇报产出与验证结果，待你确认无问题后再开始下一阶段。

1. **Phase 1：Nix 基础设施、项目结构与程序集划分**
   - `flake.nix` / `flake.lock` / `nix/*`
   - `Tunar.slnx`、`Directory.Build.props`、`Directory.Packages.props`
   - 6 个 `src/*` 与 3 个 `tests/*` 空骨架及引用关系
2. **Phase 2：`Tunar.Protocol` 与 `Tunar.Core` + 单元测试**
   - `Grpc.Tools` 生成 `Tuning.proto` C# 代码
   - `Crc16Mcrf4xx`、`FrameCodec`、`TcpTransport`（默认 `127.0.0.1:19002`）
   - `TuningService`（并发 RPC、分页发现、独立通路流、`seq` 丢帧统计）、`CsvExportService`、`PresetService`（AOT JSON + Undo/Redo）
   - `Tunar.Protocol.Tests`、`Tunar.Core.Tests`
3. **Phase 3：`Tunar.ViewModels.Abstractions`**
   - 冻结全部 ViewModel 接口与 R3 绑定契约
4. **Phase 4A（并行 A）：`Tunar.ViewModels` & `Tunar.ViewModels.Tests`**
   - 真实实现、Jab 模块、单元测试
5. **Phase 4B（并行 B）：`Tunar.ViewModels.Design` & `Tunar.App`**
   - 颜色/主题/文本资源字典、多窗口 Avalonia Views、ScottPlot 5 波形控件、Jab 根容器、Design-Time ViewModel
6. **Phase 5：CI 自动单元测试与 NativeAOT 多平台发布**
   - `.github/workflows/ci.yml`（Linux/macOS Nix + Windows NativeAOT）
   - 验证端到端构建与发布产物

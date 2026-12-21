# AGENTS.md

## 技术栈与构建约束

- **运行时与语言**: .NET 11 (`net11.0`), C# 15 (`LangVersion=15`), `Nullable=enable`, `ImplicitUsings=enable`.
- **编译门禁**: `Directory.Build.props` 全局开启 `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, `IsAotCompatible=true`, `AvaloniaUseCompiledBindingsByDefault=true`.
- **包管理**: 通过 `Directory.Packages.props` 启用 Central Package Management (CPM).
- **UI 与绘图**: Avalonia 12.1 + ScottPlot 5
- **DI 与响应式**: Jab (禁用 MSDI), cysharp/R3 + `R3Extensions.Avalonia`.
- **协议代码生成**: 使用 NuGet `Grpc.Tools`, 由 MSBuild 根据 `RP_PROTO_DIR` / `RpProtoDir` 在编译期生成 C# 代码, 不使用外部脚本或 git submodule.
- **工具链管理**: Nix + Flake Parts 统一管理 SDK 与外部依赖输入; `NativeAOT` 不支持跨 OS 交叉编译, Linux/macOS 走 Nix, Windows 走原生 runner.

## 目录与分层概览

- `src/`: 每个程序集占一个独立目录, 依赖单向向下:
  - `Tunar.Models`: 纯数据契约, 零外部依赖.
  - `Tunar.Protocol`: 帧编解码, CRC-16/MCRF4XX, 传输抽象与 TCP 客户端; Protobuf 生成类型设为 `internal`, 对外只暴露基于 `Tunar.Models` 的 API.
  - `Tunar.Core`: 领域服务 (R3 响应式封装, 丢帧统计, CSV 导出, 预设 JSON 与撤销重做栈), 零 Protobuf 与 UI 依赖.
  - `Tunar.ViewModels.Abstractions`: ViewModel 接口与不可变契约.
  - `Tunar.ViewModels`: 真实 ViewModel 实现, 共享工作区服务, Jab 模块与 `.resx` 资源.
  - `Tunar.ViewModels.Design`: 纯粹的设计时占位 ViewModel, 仅用于 XAML 预览.
  - `Tunar.App`: Avalonia Views, 主题/样式/文本资源字典, Jab 根容器与 NativeAOT 入口.
- `tests/`: 与被测程序集对应的 xUnit 单元测试工程.
- `nix/`: Flake Parts 模块 (开发 shell, 包构建与 check).
- `docs/`: 项目设计文档.

## 代码规范

- 格式, 命名与分析器规则以 `.editorconfig` 为准: Tab 缩进, UTF-8, LF, 行宽 96, file-scoped namespace, Allman 大括号, 省略默认 `private`/`internal`, 私有字段 camelCase 无下划线; `*.nix` 使用 2 空格缩进.
- 注释仅解释原因, 约束或边界, 使用 ASCII 标点且无尾部句号.

## 架构与设计约束

- **不可变优先**: 对外集合优先使用 `ImmutableArray<T>`, 动态替换的集合使用 `IReadOnlyBindableReactiveProperty<ImmutableArray<T>>`. 纯数据载体使用 `record` 或 `readonly record struct`, 不为无行为的数据组建立接口.
- **单一数据源**: 派生状态通过 R3 算子显式建模并转为 `IReadOnlyBindableReactiveProperty<T>`, 禁止在多处同步写入同一状态的多个副本; 仅允许 `ErrorMessage` / `StatusMessage` 等副作用可控的提示流使用 `Subject<T>`.
- **边界防御**: 仅在协议解析, 用户输入与文件 IO 等外部边界做校验并显式报错; 信任域内禁止冗余防御与静默吞错.
- **订阅与资源所有权**: 每个 `IDisposable` 订阅, 命令与子 ViewModel 必须有唯一所有者并在销毁或替换时释放 (如 `CompositeDisposable` / `DisposableBag`).
- **资源化**:
  - View 层所有颜色, 主题 (`Light`/`Dark`), 尺寸, 样式与界面文本必须放入 Avalonia `ResourceDictionary` / `ThemeDictionaries` / `Styles`, 禁止硬编码.
  - ViewModel 层用户可见提示文本使用 `Resources/Strings.resx` 强类型生成器 (`MSBuild:Compile`), 参数化文案缓存 `CompositeFormat`.
- **View 约定**: 所有 XAML 强制声明 `x:DataType` 指向抽象契约 (Compiled Bindings). 窗口与控件统一注入非空 ViewModel; 仅保留 XAML 加载器所需的无参构造并使用 `null!` 占位.
- **AOT 安全**: 禁用运行时反射与动态绑定; JSON 序列化统一使用 `System.Text.Json` Source Generator.

## 关键决策与踩坑记录

- **C# 15 `union`**: `PropertyValue` 使用 `public readonly union`; 对可空 union 判空使用 `.HasValue` / `.Value`, 禁止 `is not PropertyValue` 模式匹配 (`CS8121`).
- **R3 多播与冷热流**: 禁止对带 `Prepend` 的共享流使用 `.Share()` (先订阅者会同步消费初始值, 导致后订阅者丢失初始状态); 改用 `.Publish()` + 显式传入初始值 + `Connect().AddTo(disposables)`.
- **R3 API 细节**: 对外只读绑定接口为 `IReadOnlyBindableReactiveProperty<T>`, 读取当前值用 `.Value` (无 `CurrentValue`); `ToReactiveCommand` 接收 `Observable<bool>`; `ReactiveCommand<Unit>.CanExecute()` 为无参调用.
- **UI 调度**: 禁止在 View 中手写 `DispatcherTimer` + `ConcurrentQueue` 批量刷点; 统一使用 R3 `Chunk(...).ObserveOnUIThreadDispatcher()`.
- **Jab 构造歧义**: 带可选参数构造函数的类型在 `[ServiceProviderModule]` 中通过静态 `Factory` 方法注册.
- **Avalonia 12 迁移**: 原生 Wayland (`Avalonia.Wayland` + `.UseWayland()`) 仅在 Avalonia 12.1+ 提供; `TextBox.Watermark` 已弃用, 统一使用 `PlaceholderText`.
- **表格布局**: 属性表使用 `DataGrid` + `DataGridTemplateColumn` (`CanUserResizeColumns="True"`), 禁止用相互独立的 `Grid` `Auto` 列拼装表头与行.
- **离线构建**: `TreatWarningsAsErrors=true` 下离线环境触发 `NU1900`, 构建与测试时使用 `-p:NuGetAudit=false`.
- **命名与标识**: 避免与语言保留字冲突 (如用 `IsReadOnly` 而非 `ReadOnly`); 波形窗口 ID 使用 `int`.

## 工作流

1. 修改前确认所属程序集边界, DI 注册入口与相关测试.
2. 保持改动最小, 不顺带重构无关代码, 不手改 `bin/`, `obj/` 与生成文件.
3. 修改后执行与范围相称的校验:
   - 格式校验: `dotnet format Tunar.slnx --verify-no-changes --no-restore`
   - 构建: `dotnet build Tunar.slnx -p:NuGetAudit=false`
   - 测试: `dotnet test Tunar.slnx -p:NuGetAudit=false --no-build`
   - Nix 校验: `nix flake check`
4. 启动模式通过 `--mode Normal|Mock|Design` 指定 (默认 `Normal`); `Mock` 在协议层模拟设备, `Design` 为纯占位 ViewModel.

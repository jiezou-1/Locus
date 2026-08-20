# Locus 架构设计与技术实现说明

本文档专为二次开发者编写，深入解析 Locus 的整体架构、设计哲学、分层设计与核心实现机制。

---

## 🏛️ 1. 核心设计哲学：非侵入式虚拟映射 (Non-Intrusive Virtual Mapping)

传统桌面管理工具往往会直接改动文件系统（如搬移、建立软链接或重命名），这极易破坏开发环境中的路径引用与 Git 仓库结构。

**Locus 的铁律**：
1. **零文件系统写破坏**：Locus 在物理文件系统上永远是“只读探测者（Read-Only Inspector）”；
2. **虚拟与物理分离**：所有仓库（Repositories）、卡片（Cards）、分类层级均属于保存在本地 SQLite 中的**虚拟节点（VirtualNode）**；
3. **移除不伤物理**：在 Locus 中删除任何虚拟卡片或仓库，仅从 SQLite 中解除索引映射，**绝对不触碰、不删除真实物理文件**。

---

## 🧱 2. 四层 Clean Architecture 架构

```text
       ┌──────────────────────────────────────────────┐
       │             Locus.Shell.Wpf                  │
       │    (UI 表现层 / 动效引擎 / 模态系统 / 托盘)      │
       └──────────────────────┬───────────────────────┘
                              │ 依赖
                              ▼
       ┌──────────────────────────────────────────────┐
       │             Locus.Application                │
       │     (用例编排 / WorkspaceSession / 业务接口)   │
       └──────────────────┬──────────────┬────────────┘
                          │ 依赖          │ 依赖
                          ▼              ▼
  ┌─────────────────────────────┐  ┌─────────────────────────────┐
  │      Locus.Domain           │  │   Locus.Infrastructure      │
  │ (领域模型 / 聚合根 / 纯核心) │  │ (SQLite 仓储 / Windows 适配) │
  └─────────────────────────────┘  └─────────────────────────────┘
```

### 2.1 领域层 (`Locus.Domain`)
- **纯粹性**：纯 C# 编写，零第三方 NuGet 依赖，零平台特定代码；
- **聚合根 `VirtualWorkspace`**：
  - 管理虚拟节点树状结构；
  - 维护节点唯一性、父子拓扑与路径映射；
- **实体 `VirtualNode`**：
  - 包含 `Id`、`Name`、`Kind`（`Folder` / `File` / `Repository`）、`Target`（真实物理路径或子工作区引用）；
- **值对象 `RealTarget`**：
  - 封装物理目标路径与文件类型。

### 2.2 应用层 (`Locus.Application`)
- **`WorkspaceSession`**：核心用例中枢，负责：
  - 虚拟节点的增删改查、层级钻取（Drill-down）与路径面包屑计算；
  - 统一处理文件导入与 `.lnk` 快捷方式后缀自动剥离；
  - **`SearchGlobal(query)`**：全工作区穿透式深度模糊检索算法，构建反向祖先面包屑链路；
- **接口契约**：
  - `IVirtualWorkspaceStore`：虚拟工作区持久化抽象；
  - `IDirectoryReader`、`ITargetInspector`、`IFileLauncher`：系统级操作抽象，支持高扩展性单元测试（通过 `FakeFileSystem` / `InMemoryWorkspaceStore`）。

### 2.3 基础设施层 (`Locus.Infrastructure`)
- **`SqliteVirtualWorkspaceStore`**：基于 SQLite 的极速本地嵌入式持久化；
- **`WindowsFileLauncher`**：利用 Win32 `Process.Start` 启动物理文件/目录；
- **`WindowsDirectoryReader`**：物理目录内容探测与枚举。

### 2.4 表现层 (`Locus.Shell.Wpf`)
- **现代 XAML + C# 10 代码隐藏**：
  - `CardAnimations.cs`：基于自研 Fluent Motion 缓动公式的弹性入场、层叠进出与碎裂解构动画；
  - `MainWindow.xaml.cs`：主视窗交互（Lasso 框选多选、拖拽导入、Spotlight 浮层键盘导航）；
  - `ConfigWindow.xaml.cs`：模态独占设置中心、快捷键冲突录制引擎与关于帮助页；
  - `TrayIcon.cs`：基于 WinForms NotifyIcon 适配的现代精简托盘驻留；
  - `HotKeyUtils.cs` & `GlobalHotKey.cs`：Win32 底层全局热键挂钩与应用内快捷键分发。

---

## 🔒 3. 单实例互斥与跨进程唤醒

Locus 通过系统级命名互斥量与事件句柄实现进程防撞：
- **Mutex (`Locus_SingleInstance_Mutex_98AD8DB`)**：保证同一时间全局仅有一个 Locus 实例运行，重复运行第二实例时拒绝重复初始化；
- **EventWaitHandle (`Locus_Wakeup_Event_98AD8DB`)**：第二实例启动时触发信号并自行退出，第一实例侦测到信号后立即自动唤醒并激活主视窗。

---

## 🧪 4. 测试与验证策略

- **领域测试 (`Locus.Domain.Tests`)**：覆盖工作区状态变迁、节点拓扑约束、非法操作守卫；
- **用例测试 (`Locus.Application.Tests`)**：使用纯内存 Mock 验证工作区导入、模糊检索、面包屑计算与会话生命周期。

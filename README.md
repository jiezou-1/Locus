<div align="center">
  <img src="assets/LocusLogo.png" alt="Locus Logo" width="120" />
  <h1>Locus</h1>
  <p><b>高质感 · 非侵入式 · 新一代本地虚拟工作区与高频文件归类神器</b></p>

  <p>
    <a href="https://github.com/jiezou-1/Locus/releases"><img src="https://img.shields.io/badge/Release-v2.0.0-58A6FF?style=flat-square&logo=windows" alt="Release" /></a>
    <img src="https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square&logo=dotnet" alt=".NET 10" />
    <img src="https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011-0078D6?style=flat-square&logo=windows" alt="Windows" />
    <img src="https://img.shields.io/badge/Database-SQLite%203-003B57?style=flat-square&logo=sqlite" alt="SQLite" />
    <img src="https://img.shields.io/badge/License-MIT-3FB950?style=flat-square" alt="License" />
  </p>
</div>

---

## 💡 为什么选择 Locus？

在日常开发与办公中，我们经常遇到文件散落在各个磁盘分区、深层文件夹或桌面的问题。传统的整理方式要么强行移动物理文件打破项目依赖，要么在桌面堆满快捷方式。

**Locus** 采用“虚拟工作区映射（Virtual Workspace Mapping）”的全新理念：
- **零侵入物理磁盘**：不搬移、不更改物理文件，仅在本地 SQLite 中维护清晰的虚拟分层映射；
- **纯本地离线运行**：零数据上云，绝对保障个人与企业数据隐私；
- **极致桌面交互美学**：基于 .NET 10 + WPF，融入立体玻璃态视觉与自研 Fluent Motion 物理级微交互。

---

## ✨ 核心特性

- 📥 **虚拟纳管与归类**：直接拖拽本地文件、文件夹或 `.lnk` 快捷方式建立虚拟卡片；支持自定义子仓库与无限层级收纳。
- 🔍 **穿透式 Spotlight 查找**：按下 `Ctrl + F` 唤出全局悬浮检索框，穿透所有子仓库模糊匹配，支持键盘上下光标浏览与回车直达。
- 🔲 **高效框选与批量操作**：支持鼠标空白处自由框选（Lasso Drag）与 `Ctrl + A` 全选，按下 `Delete` 触发批量物理碎裂移除。
- ⚙️ **模态设置与快捷键定制**：支持全局唤醒键、查找键、全选键、删除键等全链路自定义，并提供实时按键冲突检测。
- 🛡️ **单实例与安全退出**：系统级 Mutex 互斥防冲撞，跨进程事件唤醒，托盘驻留与安全退出保障。

---

## 🏗️ 架构分层 (Clean Architecture)

```text
src/
├── Locus.Domain/            # 领域核心层 (聚合根/实体/值对象/领域规则，纯 C# 零外部依赖)
├── Locus.Application/       # 应用服务层 (用例/工作区会话/全局检索/业务接口定义)
├── Locus.Infrastructure/    # 基础设施层 (SQLite 仓储/物理文件探测/序列化实现)
└── Locus.Shell.Wpf/         # 表现层 (WPF 10 / Fluent Motion 动效引擎 / 模态设置 / 视觉资产)
tests/
├── Locus.Domain.Tests/      # 领域规则与数据模型单元测试
└── Locus.Application.Tests/ # 应用会话与检索用例自动化测试
```

---

## 🚀 快速上手 (开发者编译)

### 环境要求
- Windows 10 / Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) 或 Visual Studio 2022 / JetBrains Rider

### 一键构建与测试
```bash
# 1. 还原与编译
dotnet build Locus.slnx

# 2. 运行全部单元测试
dotnet test Locus.slnx

# 3. 启动应用
dotnet run --project src/Locus.Shell.Wpf
```

---

## ⌨️ 默认快捷键一览

| 功能操作 | 默认快捷键 | 说明 |
| :--- | :--- | :--- |
| **全局唤醒 / 隐藏** | `Ctrl + Shift + Space` | 任何界面下一键呼出或隐藏主窗口 |
| **快速聚焦查找栏** | `Ctrl + F` | 呼出 Spotlight 全局穿透模糊查找 |
| **全选当前视图** | `Ctrl + A` | 快速选中当前工作区所有卡片 |
| **批量移除映射** | `Delete` | 批量解除虚拟映射（不伤真实物理文件） |
| **返回 / 取消选择** | `Escape` | 返回上级仓库或取消多选状态 |

*(所有快捷键均可在设置中心自由录制修改与一键重置)*

---

## 🤝 贡献与反馈

- **开源协议**：本项目基于 [MIT License](LICENSE) 授权开源。
- **问题反馈**：如有建议或 Bug，欢迎直接发邮件至 `felix.run.on@gmail.com` 或提交 PR。

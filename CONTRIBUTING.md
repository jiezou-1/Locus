# 贡献指南 (Contributing to Locus)

感谢你对 Locus 的关注与支持！我们非常欢迎来自社区的 Issue 建议、Bug 修复和功能改进。

---

## 🛠️ 本地开发流程

1. **Fork 本仓库** 到你自己的 GitHub 账号；
2. **克隆代码**：
   ```bash
   git clone https://github.com/your-username/Locus.git
   cd Locus
   ```
3. **创建特性分支**：
   ```bash
   git checkout -b feat/your-feature-name
   # 或者修复 Bug
   git checkout -b fix/issue-description
   ```
4. **编译与运行**：
   ```bash
   dotnet build Locus.slnx
   dotnet run --project src/Locus.Shell.Wpf
   ```
5. **执行单元测试**：
   在提交 PR 前，请务必确保所有单元测试通过：
   ```bash
   dotnet test Locus.slnx
   ```

---

## 📐 代码规范与原则

- **遵循 Clean Architecture**：
  - `Locus.Domain` 严禁引用外部库或平台特定 API；
  - 核心业务逻辑应编写在 `Locus.Application`，避免在 WPF 表现层中编写厚重的业务逻辑；
- **非侵入式原则**：任何新增功能必须遵守“移除虚拟节点绝不删除真实文件”的铁律；
- **UI 风格一致性**：保持暗黑半透明、高对比度微高光以及利落微圆角（`4px`）的工业级视觉语言。

---

## 📮 提交 Pull Request

1. 保持 Commit 信息清晰精炼（推荐 Angular Commit 规范，如 `feat: add xxx`、`fix: resolve xxx`）；
2. 确保 PR 描述中清晰阐述改动动机与测试结果；
3. 提交 PR 至 `main` 分支，维护者会尽快进行 Code Review。

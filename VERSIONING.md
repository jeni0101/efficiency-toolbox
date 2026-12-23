# 版本迭代与多机协作管理规范（VERSIONING）

本仓库采用 **单一版本源（`VERSION`）+ 语义化版本（SemVer）+ 主干发版（`main` + `vX.Y.Z` 标签）** 进行长期迭代管理。本地固定目录为 `efficiency-toolbox`，所有历史版本均通过 Git 提交与标签追溯，不再在磁盘上拷贝多个带版本号的旧目录。

---

## 1. 版本号规则（Semantic Versioning）

仓库根目录的 `VERSION` 文件为唯一版本源，格式为 `MAJOR.MINOR.PATCH`（如 `1.1.0`）：

| 版本段 | 递增场景 | 示例 |
|---|---|---|
| **MAJOR（主版本）** | 架构级重构、不兼容的插件协议或配置结构重大变更 | `1.x.x → 2.0.0` |
| **MINOR（次版本）** | 向下兼容的新功能、新模块/新插件、显著交互体验升级 | `1.0.0 → 1.1.0` |
| **PATCH（修订版）** | 缺陷修复、性能/文字微调、打包与文档修正 | `1.1.0 → 1.1.1` |

### `1.x` 配置与多版本兼容承诺
- 整个 `1.x` 系列**固定沿用同一数据目录 `%LocalAppData%\WangStudio\Toolbox10\` 与单实例标识 `WangStudio.Toolbox10.Activate`**，确保从 `1.0 → 1.1 → 1.2 ...` 升级时，用户设置、DPAPI 加密 API Key、AI 历史对话、刀线收藏/模板及包装设计生图配置 100% 无缝延续。
- 主程序 `提效工具箱.exe` 与外部插件 `PackagingDesignPlugin.dll` 版本始终同步（4 位程序集版本 `X.Y.Z.0`）。

---

## 2. 分支与提交规范

- **`main`**：唯一稳定主干分支，始终保持可编译、回归通过、开箱即用。
- **日常小改动**：先拉取 `main` 最新代码再开发，验证通过后直接提交并推送。
- **中大型功能 / 实验性重构**：从 `main` 拉出短期功能分支，验收通过后合并回 `main`：
  - 新功能：`feat/<简短主题>`（如 `feat/packaging-3d-preview`）
  - 缺陷修复：`fix/<简短主题>`（如 `fix/dieline-slot-width`）
- **提交信息前缀（Conventional Commits）**：
  - `feat:` 新功能 / 新插件
  - `fix:` Bug 修复
  - `refactor:` 重构（不改变外部行为）
  - `docs:` 仅文档/说明变更
  - `chore:` 构建、测试脚本、版本管理维护
  - `release:` 正式版本发布（配合 `vX.Y.Z` 标签）

---

## 3. 日常迭代与多机协作速查（`版本管理.ps1`）

在仓库根目录执行：

```powershell
# 1. 查看当前版本、Git 同步状态、最近标签、EXE/插件实际版本与临时垃圾体积
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 status

# 2. 换电脑/开工前：一键安全拉取 GitHub 最新代码与标签（仅 fast-forward，防止误覆盖）
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 sync

# 3. 同步 VERSION 至全部源码并联动编译主程序 + 包装设计插件
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 build

# 4. 运行自动化回归测试（-Quick 运行核心快测；默认运行全部 11 步回归）
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 test -Quick
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 test -SkipUiAudit

# 5. 一键清理 验收1.0 下被忽略的临时测试产物（保留全部 Git 追踪的截图与报告）
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 clean

# 6. 正式发版（先在 更新日志.md 写好新版本说明，再执行一键同步→编译→回归→清理→提交→打标→推送）
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 release -Version 1.2.0 -Note "本次核心更新摘要" -Push
```

---

## 4. 版本回滚方式

如需回退至任意历史正式版本（例如 `v1.0.0`）：

```powershell
# 查看历史发布标签
git tag -l --sort=-creatordate

# 仅临时检出检查某旧版本（不破坏 main）
git checkout v1.0.0

# 回到最新主干
git checkout main
```

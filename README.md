# 提效工具箱（Efficiency Toolbox · 当前版本 v1.2.0）

面向 Windows 64 位（.NET Framework 4.8 / WPF）的 **AI 伴随式多任务印前与包装工程效率工作台**，内置**文版提取**、**流水码**、**包装校验**、**包装刀线（148 款盒型 + 生产模切工艺）**四大离线核心引擎，并随附官方热插拔**包装设计插件（提示词主导 2D 排版 + 16 款矢量认证图库 + Figma 协同画板 + AI 生图）**、统一「设置 → AI → 生图 API」与完整版本迭代管理体系。

---

## 核心特性

- **左/右双侧镜像悬浮窗 + 零闪屏抽屉工作区**：启动默认停靠屏幕边缘并垂直居中，支持**默认右侧与左侧镜像自由切换**（图标栏、设置页与命令面板同步持久化），窄窗跨屏平移与展开态双分区过渡零闪屏；进入任意工具时平滑拉出工作区并保持 **AI 对话栏常驻可见**。
- **全能 AI 助手（流式实时状态 · 历史对话留存 · 界面视觉代操作）**：
  - 离线零配置意图路由 + 在线 OpenAI 兼容接口（强制 TLS 1.2、Windows DPAPI 密钥加密、路径别名脱敏）。
  - 真实 SSE 流式输出、升级包装盒推理与自检修复、自适应宽屏 Markdown 表格/多行代码块渲染与最高 16 轮连续工具协作。
  - 支持「界面感知」（视觉模型读图 / 纯文本模型自动降级）、本地持久化历史对话（最多留存 60 条）与全软件操控。
- **四大内置工具 + 官方独立包装设计插件**：
  - **文版提取（`Ctrl+2`）**：PDF 矢量键位与客户 Logo 自动分离、原页框选、键位图框选/套索/点选删除与按文件撤销、单文件配色覆写、批量导出 PNG/SVG 及命令行批处理。
  - **流水码（`Ctrl+3`）**：Code 128/39/93、ITF、EAN-13/8、UPC-A 批量生成、锐角白纸整版/单码滚轮跟随光标无级缩放（25%–800%）与拖拽平移、CutContour 专色刀线、按箱分批 CSV/PDF/SVG 导出与续接下一批。
  - **包装校验（`Ctrl+4`）**：PDF / 兼容 AI 稿像素与结构比对、自动画板对齐、本地 PP-OCRv4 离线差异文字识别、左旧右新并排同步缩放定位与成套 HTML/PNG 报告（原稿始终只读）。
  - **包装刀线（`Ctrl+5`）**：148 款参数化包装盒型（含 20 款飞机盒与 8 款厂用实产飞机盒 `N15–N22`）、真互锁 1-2-3 下别底修复、全局避位水口与实体圆角宽锁槽、可选紫色反压线图层、12 档厂用瓦楞纸材预设、绿色部位标注与「改哪亮哪」实时高亮联动，一键导出 1:1 毫米级 SVG / DXF / 专色 PDF / 核尺寸图 / 加工工单 / JSON。
  - **包装设计（独立热插拔插件 `Plugins\PackagingDesignPlugin.dll`）**：通过宿主刀线桥接实时同步当前刀线结构，以用户自由提示词为主导（含 AI 澄清提问），内置 **16 款标准矢量认证/物流图标图库**、离线 2D 刀线内排版与 1:1 mm SVG 导出、**Figma 极简 60fps 四光标协同画板**、多参考图管理与专注创意的 3 标签面板（`【内容】【参考图】【生成】`），无缝衔接统一「设置 → AI → 生图 API」。
- **统一「设置 → AI → 生图 API」**：集中管理 OpenAI 兼容中转站（默认模型 `gpt-image-2.6`）、Google Gemini 原生生图 (Nano Banana)、火山方舟豆包 Seedream、阿里百炼通义万相与自定义协议，支持自定义常用模型快选、在线「拉取可用模型」、Windows DPAPI 独立加密（可选复用主 AI 密钥）、一键「测试连接」与配置变更实时同步。
- **ClearType 锐利排版与双主题体系**：统一 Windows 原生 `Segoe UI Variable Text + Microsoft YaHei UI` ClearType 清晰渲染、Studio Graphite 深色（默认）与 Daylight 浅色一键切换、24×24 建筑精度 1.5px 线性图标。
- **1.x 稳定配置隔离**：整个 `1.x` 系列统一独立存储于 `%LocalAppData%\WangStudio\Toolbox10\`，版本升级无缝延续设置、密钥、历史对话、刀线库与包装设计配置。

---

## 目录结构

```text
efficiency-toolbox/
├── VERSION                    # 单一版本源（当前 1.2.0）
├── 版本管理.ps1                # 一键同步 / 版本号对齐 / 联动编译 / 回归测试 / 清理 / 发版总控脚本
├── VERSIONING.md              # 语义化版本迭代与多机协作规范
├── 更新日志.md                 # 全版本演进日志（v1.2.0 / v1.1.0 / v1.0.0）
├── 使用说明.txt                # 用户操作手册与快捷键速查
├── 提效工具箱1.0/              # 开箱即用的完整便携运行包（EXE、插件 DLL、运行时 DLL、OCR 模型、示例与许可）
│   ├── 提效工具箱.exe
│   ├── 提效工具箱.exe.config
│   ├── Plugins/               # 外部热插拔扩展插件（含官方 PackagingDesignPlugin.dll）
│   ├── OCR/                   # PP-OCRv4 本地离线推理模型
│   ├── 包装校验示例/           # 包装校验开箱示例 PDF 与报告
│   ├── 许可证/                 # 第三方开源组件许可声明
│   └── 使用说明.txt
├── 源码1.0/                    # 全部 C# 5 / WPF 源码、内置适配器、包装设计独立插件与 11 步回归套件
│   ├── AI/                    # 离线意图路由、AI 编排器、历史对话持久化、OpenAI 兼容流式客户端
│   ├── Core/                  # 左右镜像抽屉壳层、配置迁移存储、插件治理、多标签主机、设置/帮助/动效
│   ├── Dieline/               # 包装刀线 148 盒型引擎、生产模切工艺、工艺自检、DXF/SVG/PDF 导出与用户库
│   ├── Extractor/             # 文版提取会话与视图
│   ├── Plugins/               # 内置适配器、PackagingDesign 独立插件、SamplePlugin 范例、插件开发约束.md
│   ├── Serial/                # 流水码排版引擎、PDF/SVG 导出与视图
│   ├── tests/                 # 11 步全量自动化回归、包装设计 236 项测试、1.x 验收与双主题 UI 审查
│   └── 编译.ps1                # 一键 Framework64 csc.exe 联动编译主程序与独立插件
└── 验收1.0/                    # 精选双主题实机 UI 截图与功能验收截图
```

---

## 快速使用（开箱即用）

- **运行要求**：Windows 64 位、系统内置 `.NET Framework 4.8`（若启用包装校验离线 OCR，需安装 Microsoft Visual C++ 2015–2022 x64 运行库）。
- **直接运行**：拉取或下载仓库后，直接双击 `提效工具箱1.0\提效工具箱.exe` 即可运行，无需安装与编译；请保留同级目录下的全部 DLL、`提效工具箱.exe.config`、`Plugins`、`OCR`、`包装校验示例` 与 `许可证` 文件夹。

---

## 源码编译、回归测试与版本迭代管理

> **编译环境**：仅需 Windows 64 位系统内置 `.NET Framework 4.8`（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，**严格 C# 5 语法**），零 Visual Studio / 外部 SDK 依赖。

推荐使用仓库根目录的 **`版本管理.ps1`** 完成日常拉取、构建、测试、清理与发版（详见 [VERSIONING.md](VERSIONING.md)）：

```powershell
# 查看当前版本、Git 同步状态、标签、EXE/插件实际版本与临时垃圾统计
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 status

# 换电脑/开工前一键安全拉取 GitHub 最新代码与标签（仅 fast-forward）
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 sync

# 同步 VERSION 并一键联动编译主程序 + 包装设计独立插件
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 build

# 运行核心回归套件（或省略 -Quick 跑全部 11 步全量回归）
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 test -Quick

# 安全清理 验收1.0 中被忽略的临时测试产物
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 clean

# 正式发布新版本（校验更新日志 -> 同步版本 -> 编译 -> 回归 -> 清理 -> 提交打标 -> 推送）
powershell -NoProfile -ExecutionPolicy Bypass -File .\版本管理.ps1 release -Version 1.2.0 -Note "更新摘要" -Push
```

### 测试隔离环境变量
- `TOOLBOX_CONFIG_DIR` / `TOOLBOX_SETTINGS_PATH`：重定向配置文件、历史对话、刀线用户库与包装设计配置位置并跳过自动迁移（兼容旧变量 `TOOLBOX70_*`）。
- `TOOLBOX_LOCALAPPDATA`：重定向完整 `WangStudio\Toolbox*` 根目录（适用于隔离配置迁移矩阵测试）。

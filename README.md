<div align="center">
  <img src="docs/assets/screens.png" alt="课业助手 · AI 课业辅导系统" width="100%" />
</div>

<h1 align="center">课业助手 · AI 课业辅导系统</h1>

<p align="center">
  家长拍一张作业照，AI 自动完成 <b>切题 → 判题 → 错因诊断 → 步骤讲解</b>，<br/>
  再把错题收进错题本，按错因生成<b>靶向变式训练</b>，孩子随时能问 <b>AI 老师</b>，家长在学情看板里看到一周变化。
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-3da639?style=flat-square" alt="License" /></a>
  <img src="https://img.shields.io/badge/.NET-9.0-512BD4?style=flat-square&logo=dotnet&logoColor=white" alt=".NET 9" />
  <img src="https://img.shields.io/badge/Vue-3.x-42b883?style=flat-square&logo=vuedotjs&logoColor=white" alt="Vue 3" />
  <img src="https://img.shields.io/badge/uni--app-微信小程序%20%2F%20H5-2b7fff?style=flat-square" alt="uni-app" />
  <img src="https://img.shields.io/badge/SQL%20Server-2016%2B-CC2927?style=flat-square&logo=microsoftsqlserver&logoColor=white" alt="SQL Server" />
  <img src="https://img.shields.io/badge/PRs-welcome-brightgreen?style=flat-square" alt="PRs Welcome" />
</p>

<p align="center">
  <b>中文</b> · <a href="README.en.md">English</a>
</p>

---

## 💡 为什么做这个项目

辅导孩子写作业，最耗时间的不是"讲"，而是这三件事：

| 痛点 | 课业助手的做法 |
| --- | --- |
| 一页练习册几十道题，逐题批改、逐题讲，家长先累了 | 拍照上传（单次最多 5 张），后台异步切题、判对错、标出错因、给出分步讲解 |
| 错题抄了一本又一本，下次考试照样错 | 错题自动入库，按错因生成"换数字"的**变式题**，连对升难度、连错降难度 |
| 讲一遍听不懂，家长也不知道自己讲清没有 | 每道题都能追问 **AI 老师**（多轮对话，苏格拉底式引导，而不是直接给答案） |
| 孩子到底哪块弱？全凭感觉 | 家长学情看板：本周作业数 / 错题数 / 训练完成率 / 薄弱知识点 / AI 周摘要 |

> 面向 **家长 + 一个孩子** 的作业辅导场景：微信小程序为主，同一套代码可发布 H5 / App / 鸿蒙。MVP 免费使用。

---

## ✨ 核心能力

| 模块 | 能力 |
| --- | --- |
| 📷 **作业分析** | 拍照 / 相册上传 → 自动切题 → OCR 誊写学生作答 → 判对错 → 错因诊断 → 解题步骤与讲解；几何题自动裁示意图；印刷题干 / 学生手写 / 老师红笔分层识别；证明题等开放题支持人工确认 |
| 📕 **错题本** | 判错自动收录，按待复习 / 已复习 / 已掌握筛选，记录错因与解题步骤 |
| 🎯 **靶向训练** | 依据近期错因生成约 5 道变式题；支持草稿、拍照上传作答、批量判分；训练记录可续做 |
| 🧑‍🏫 **问 AI 老师** | 单题多轮对话，支持文字 / 语音提问与快捷追问，单会话最多约 10 轮 |
| 👨‍👩‍👧 **家长学情** | 周概览、薄弱知识点掌握度、AI 周摘要、学情动态流水 |
| 🔐 **多种登录** | 微信一键登录、手机号验证码、邮箱验证码、账号密码（图形验证码 + JWT 刷新） |
| 🔑 **个人大模型（BYOK）** | 家长可配置自己的大模型 API：通义千问、DeepSeek、OpenAI、豆包、自定义 BaseURL 等；Key 服务端加密存储；启用后**上传作业不限次** |
| 📊 **用量可观测** | 每次大模型调用写入 `LlmUsageLogs`，脚本一键按日/按用户查询 |

---

## 🔄 一条作业的旅程

```mermaid
flowchart LR
    subgraph parent["家长端"]
        A["拍照上传作业"] --> B["分析进度页"]
        B --> C["结果页：对错 / 错因 / 薄弱点"]
        C --> D["题目详情：分步讲解"]
        D --> E["问 AI 老师"]
        C --> F["错题本"]
        C --> G["靶向变式训练"]
        F --> G
        G --> H["训练结果与总结"]
    end
    subgraph center["家长中心"]
        I["学情看板 / 周摘要 / 动态流水"]
    end
    C --> I
    H --> I
```

---

## 🏗 系统架构

```mermaid
flowchart TB
    FE["uni-app 前端<br/>微信小程序 / H5 / App / 鸿蒙"] -->|HTTPS + JWT| API["HomeworkTutor.Api<br/>ASP.NET Core 9 · Swagger"]
    API --> DB[("SQL Server<br/>SqlSugar ORM")]
    API -.->|可选| REDIS[("Redis Stream<br/>双队列")]
    API -.->|可选| QDRANT[("Qdrant<br/>公共题库向量")]

    REDIS --> W1[CursorAnalysisWorker<br/>平台引擎]
    REDIS --> W2[PersonalAnalysisWorker<br/>个人模型引擎]
    DB --> W1
    DB --> W2
    DB --> W3[VariantPrepWorker<br/>变式题预生成]
    DB --> W4[PublicQuestionIndexJob<br/>公共题向量索引]

    W1 --> LLM1["平台视觉大模型"]
    W2 --> LLM2["用户自带模型<br/>OpenAI 兼容接口"]
    W1 --> DB
    W2 --> DB
    W3 --> DB
```

**渐进式架构**：Redis 不是硬依赖。没有 Redis 时自动退化为 SQL 限流 + 数据库扫库模式，本地开发零中间件即可跑通；上量时再接入 Redis Stream 双队列。

---

## 🧠 工程上值得一说的几点

- **双引擎、双队列、互不回退**：提交作业时一次性判定走「平台引擎」还是「个人大模型引擎」，各自独立的 Worker、额度与限流（在途并发 + 每分钟速率），失败退回当日次数，避免个人 Key 失效时打爆平台配额。
- **判题是"脏活"，所以做了分工**：视觉模型只负责它擅长的——看图切题、誊写作答、判对错、写讲解；错因归类、变式生成、相似题检索由规则与向量检索补齐，而不是指望一个 Prompt 解决所有问题。
- **向量检索是"加速器"不是"裁判"**：分析前检索相似题，高/中相似时只缩短输出要求，**仍完整调用大模型判题**；相似题与历史解析只做辅助，不替代作答判定（设计取舍见 `docs/公众号/08-向量检索取舍`）。
- **判不准就交给家长**：证明题 / 开放题这类模型没把握的题标记「待确认」，由家长点"我判对了 / 我判错了"人工确认，结果回流错题本。
- **成本与配额可算账**：平台额度每日每孩子 3 次，失败不计次、删除不返还；个人模型不限次；所有调用落 `LlmUsageLogs`。
- **一套前端五个端**：uni-app（Vue 3 + TypeScript + Vite）一套代码编译到微信小程序 / H5 / App / 鸿蒙，KaTeX 渲染数学公式。

---

## 🧱 技术栈

| 层 | 选型 |
| --- | --- |
| 前端 | uni-app 3（Vue 3 + TypeScript + Vite）、KaTeX |
| 后端 | .NET 9 / ASP.NET Core Web API、JWT Bearer、Swashbuckle（Swagger） |
| 后台任务 | .NET Worker Service × N（双分析引擎、变式预生成、向量索引、Key 探活） |
| 数据访问 | SqlSugarCore、SQL Server |
| 可选中间件 | Redis（Stream 队列 / 限流）、Qdrant（向量检索）、Ollama + BGE-M3（本地 Embedding） |
| 文档处理 | SixLabors.ImageSharp（切图/压缩）、NPOI、PdfPig |
| 通知 | MailKit（SMTP 邮件验证码）、微信订阅消息 / 公众号回调 |

---

## 🚀 快速开始

### 环境要求

- .NET SDK **9.0**
- Node.js **18+**（推荐 20）
- SQL Server 2016+（本机或 Docker 均可）
- 可选：Redis、Qdrant（`backend/docker-compose.yml` 提供 Qdrant）

### 1. 初始化数据库

按文件名顺序执行 `backend/database/` 下的脚本：

```powershell
# 例：用 sqlcmd 依次执行
Get-ChildItem backend/database/*.sql | Sort-Object Name | ForEach-Object {
  sqlcmd -S localhost,1433 -U sa -P "<你的密码>" -d HomeworkTutor -i $_.FullName
}
```

演示账号与种子数据见 `backend/database/003_dev_seed.sql`。

### 2. 配置（密钥不入库）

仓库里的 `appsettings.json` 只保留占位符；真实配置放到**本地** `appsettings.Development.json`（已被 `.gitignore` 忽略）：

```jsonc
// backend/src/HomeworkTutor.Api/appsettings.Development.json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=localhost,1433;Database=HomeworkTutor;User Id=sa;Password=你的密码;TrustServerCertificate=True;Encrypt=False"
  },
  "Jwt": { "SigningKey": "至少32位的随机字符串" },
  "Cursor": { "Enabled": true, "ApiKey": "你的平台大模型 Key" }
}
```

个人大模型 Key 由用户在 App 内配置，服务端加密存储（Api 与 Worker 需使用同一套加密密钥）。

### 3. 启动后端

```powershell
cd backend
dotnet run --project src/HomeworkTutor.Api --launch-profile http   # http://localhost:5178/swagger
dotnet run --project src/HomeworkTutor.Worker                     # 另开一个终端
```

### 4. 启动前端

```powershell
cd frontend
npm install
npm run dev:h5            # 浏览器联调，已代理到 :5178
npm run dev:mp-weixin     # 编译小程序，用微信开发者工具打开 frontend/dist/dev/mp-weixin
```

小程序真机调试：在微信开发者工具勾选「不校验合法域名」，并把 `src/config.ts` 的接口地址改为本机局域网 IP。

### 本地演示发布

演示环境与开发端口分离（开发 5178 / 演示 8080），一键脚本：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish-demo.ps1 -Start
```

---

## 📁 项目结构

```text
.
├── backend/
│   ├── src/
│   │   ├── HomeworkTutor.Api/             # Web API（Controllers / 中间件 / Swagger）
│   │   ├── HomeworkTutor.Application/     # 应用服务、用例编排
│   │   ├── HomeworkTutor.Domain/          # 领域模型
│   │   ├── HomeworkTutor.Infrastructure/  # 持久化、LLM 网关、队列、加密、存储
│   │   └── HomeworkTutor.Worker/          # 后台 Worker（双分析引擎 / 变式预生成 / 索引）
│   ├── database/                          # SQL Server 初始化与迁移脚本（按编号执行）
│   ├── docker-compose.yml                 # 可选依赖（Qdrant）
│   └── HomeworkTutor.sln
├── frontend/                              # uni-app（Vue3 + TS）小程序 / H5 / App / 鸿蒙
│   └── src/pages/                         # 首页、上传、进度、结果、详情、错题本、训练、AI 老师、家长...
├── design/prototype/                      # 高保真 HTML 原型（13 屏，可直接浏览器打开）
├── docs/                                  # 需求、API、测试报告、部署与架构连载文章
├── deploy/demo/                           # 独立演示部署目录
├── scripts/                               # 演示发布、用量查询等运维脚本
├── 用户手册/                              # 产品说明书 / 操作 SOP / 用户手册
└── docs/assets/                           # README 宣传图
```

---

## 📚 文档导航

| 文档 | 内容 |
| --- | --- |
| [docs/功能说明.md](docs/功能说明.md) | 当前代码已实现能力全景 |
| [docs/REQUIREMENTS_v1.md](docs/REQUIREMENTS_v1.md) | 需求规格 |
| [docs/API.md](docs/API.md) | API 清单 |
| [docs/PROJECT_TEST_REPORT.md](docs/PROJECT_TEST_REPORT.md) | 测试报告 |
| [docs/DEMO_DEPLOY.md](docs/DEMO_DEPLOY.md) · [docs/RELEASE_CHECKLIST.md](docs/RELEASE_CHECKLIST.md) | 部署与发布清单 |
| [docs/个人模型设计方案.md](docs/个人模型设计方案.md) | BYOK 个人大模型方案 |
| [docs/架构扩容方案-面向用户.md](docs/架构扩容方案-面向用户.md) | 从单机演示到水平扩容的路线 |
| [docs/可优化项.md](docs/可优化项.md) | 暂缓项与决策记录（如高相似题复用解析、VLM 私有化） |
| [用户手册/](用户手册/) | 面向家长的产品功能说明书与操作 SOP |
| [docs/公众号/](docs/公众号/) | **架构连载**：技术选型 → 功能设计 → 架构设计 → 双引擎与额度 → Redis 可选 → 判作业的脏活 → 缩短耗时 → 向量检索取舍 → 上线复盘 |

---

## 🗺 Roadmap

- [ ] 真实的视觉大模型私有化方案（Qwen2.5-VL 等，OpenAI 兼容接口接入）——见 `docs/可优化项.md` OPT-002
- [ ] 高分相似题「只誊写判对错 + 复用解析」灰度验证——OPT-001
- [ ] 生产化：Redis + 对象存储 + 可观测性、Worker 水平扩展、API 多实例——OPT-003
- [ ] 家长周报推送（微信订阅消息 / 公众号模板消息）
- [ ] 多孩子档案与更多学科深度内容

---

## 🤝 参与贡献

- 发现 Bug 或有想法？欢迎开 [Issue](../../issues)。
- 觉得项目有意思？点个 **Star ⭐** 是最大的鼓励，也让更多家长和开发者看到它。
- 欢迎 PR：文档勘误、前端体验优化、Prompt 与判题策略改进、测试补充。

## 📄 License

[MIT](LICENSE) © 2026 GratitudeMan

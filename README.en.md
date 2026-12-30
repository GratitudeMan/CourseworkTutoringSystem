<div align="center">
  <img src="assets/screens.png" alt="AI Homework Tutor" width="100%" />
</div>

<h1 align="center">Coursework Tutoring System · AI Homework Tutor</h1>

<p align="center">
  Snap a photo of your kid's homework worksheet.<br/>
  AI does <b>question segmentation → grading → error-cause diagnosis → step-by-step explanation</b>,<br/>
  then builds a wrong-question book, generates <b>targeted variant drills</b>, and lets the kid ask an <b>AI teacher</b>.<br/>
  Parents see a weekly learning dashboard.
</p>

<p align="center">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-3da639?style=flat-square" alt="License" /></a>
  <img src="https://img.shields.io/badge/.NET-9.0-512BD4?style=flat-square&logo=dotnet&logoColor=white" alt=".NET 9" />
  <img src="https://img.shields.io/badge/Vue-3.x-42b883?style=flat-square&logo=vuedotjs&logoColor=white" alt="Vue 3" />
  <img src="https://img.shields.io/badge/uni--app-WeChat%20Mini%20Program%20%2F%20H5-2b7fff?style=flat-square" alt="uni-app" />
  <img src="https://img.shields.io/badge/SQL%20Server-2016%2B-CC2927?style=flat-square&logo=microsoftsqlserver&logoColor=white" alt="SQL Server" />
</p>

<p align="center">
  <a href="README.md">中文</a> · <b>English</b>
</p>

---

> **Note**: The product UI, documentation and comments are Chinese-first (built for K-12 parents in China). This page is a quick English overview for international developers; code and architecture speak for themselves.

## What it does

A full-stack AI homework tutor for **one parent + one child** (primary school, math-focused), shipping primarily as a WeChat Mini Program from one uni-app codebase (Mini Program / H5 / App / HarmonyOS).

| Module | Capability |
| --- | --- |
| 📷 Homework analysis | Upload up to 5 photos → segment questions → OCR the student's handwriting → grade → diagnose error causes → generate a step-by-step explanation (geometry diagrams are auto-cropped; printed text / handwriting / red-pen marks are separated; proof questions can be confirmed manually) |
| 📕 Wrong-question book | Wrong answers are collected automatically; filter by *to review / reviewed / mastered* |
| 🎯 Targeted drills | ~5 variant questions generated from recent error causes; drafts, photo-upload answers, batch grading, resumable sessions |
| 🧑‍🏫 Ask the AI teacher | Multi-turn Socratic tutoring per question (text + voice), up to ~10 turns / session |
| 👨‍👩‍👧 Parent dashboard | Weekly overview, weak knowledge points, AI weekly summary, activity feed |
| 🔐 Auth | WeChat login, phone/email OTP, password + captcha, JWT refresh |
| 🔑 Bring your own LLM (BYOK) | Parents can plug in their own vision LLM (Qwen-VL, DeepSeek, OpenAI, Doubao, custom OpenAI-compatible base URL). API keys are encrypted at rest; BYOK users get unlimited uploads |
| 📊 Usage tracking | Every LLM call is logged to `LlmUsageLogs` with a query script |

## Architecture at a glance

```mermaid
flowchart LR
    FE["uni-app frontend<br/>WeChat Mini Program / H5 / App"] -->|HTTPS + JWT| API["HomeworkTutor.Api<br/>ASP.NET Core 9"]
    API --> DB[("SQL Server<br/>SqlSugar")]
    API -. optional .-> REDIS[("Redis Stream<br/>dual queues")]
    API -. optional .-> QD[("Qdrant<br/>vector index")]
    REDIS --> W1[CursorAnalysisWorker]
    REDIS --> W2[PersonalAnalysisWorker]
    DB --> W1
    DB --> W2
    W1 --> LLM1[Platform vision LLM]
    W2 --> LLM2[User's own LLM<br/>OpenAI-compatible]
    W1 --> DB
    W2 --> DB
```

Engineering highlights:

- **Dual engines, dual queues, no silent fallback.** Each submission is routed once — platform engine or user's own LLM engine — with independent workers, quotas and throttling (in-flight + per-minute rate). Failures refund the daily quota.
- **Redis is optional.** Without Redis the system degrades to SQL throttling + DB polling; add Redis Streams when scaling up.
- **Grading is messy work, so it is split up.** The vision model does segmentation / transcription / grading / explanation; error taxonomy, variant generation and similar-question retrieval are handled with rules and vector search.
- **Vector search is an accelerator, not the judge.** Similar questions may shorten the required output, but the LLM still grades the actual paper.
- **One frontend, five targets.** uni-app 3 (Vue 3 + TypeScript + Vite), KaTeX for math.

## Tech stack

.NET 9 (ASP.NET Core Web API, Worker Services, JWT, Swagger) · SqlSugar + SQL Server · uni-app 3 (Vue 3 + TS + Vite) · optional Redis Streams / Qdrant / Ollama (BGE-M3 embeddings) · ImageSharp / NPOI / PdfPig / MailKit.

## Quick start

Prerequisites: .NET SDK 9, Node.js 18+, SQL Server 2016+ (Redis / Qdrant optional).

```powershell
# 1) Run SQL scripts in backend/database/ in filename order
# 2) Put real secrets in local appsettings.Development.json (git-ignored); appsettings.json only has placeholders
cd backend
dotnet run --project src/HomeworkTutor.Api --launch-profile http   # http://localhost:5178/swagger
dotnet run --project src/HomeworkTutor.Worker                     # second terminal

cd frontend
npm install
npm run dev:h5            # browser, proxied to :5178
npm run dev:mp-weixin     # then open frontend/dist/dev/mp-weixin in WeChat DevTools
```

This repository contains the frontend and backend source code only (database scripts included); design docs, prototypes, deployment scripts and test data are not published. See the Chinese [README.md](README.md) for the full feature overview.

## Contributing

Issues and PRs are welcome. If this project helps you, a ⭐ Star goes a long way.

## License

[MIT](LICENSE) © 2026 GratitudeMan

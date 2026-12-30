# AI课业辅导系统

前后端分目录：

```text
01.课业辅导系统/
├── backend/          # .NET 9 API + Worker + 数据库脚本
│   ├── src/
│   ├── database/
│   ├── test-data/
│   └── HomeworkTutor.sln
├── frontend/         # uni-app（Vue3 + TS）微信小程序 / H5 / App / 鸿蒙
├── docs/             # 需求与测试报告
└── design/           # HTML 原型
```

## 后端

```powershell
cd backend
dotnet run --project src/HomeworkTutor.Api --launch-profile http
dotnet run --project src/HomeworkTutor.Worker
```

- Swagger: http://localhost:5178/swagger
- 开发期固定 `studentId=1`

## 前端（uni-app）

```powershell
cd frontend
npm install
npm run dev:h5          # 浏览器联调（代理到 :5178）
npm run dev:mp-weixin   # 微信小程序（用开发者工具打开 frontend/dist/dev/mp-weixin）
```

小程序开发时请在微信开发者工具中勾选「不校验合法域名」，并把 `src/config.ts` 里的地址改成你电脑局域网 IP（真机调试需要）。

### 已实现页面

| 页面 | 路径 |
|------|------|
| 上传作业 | `pages/home/index` |
| 分析进度 | `pages/progress/index` |
| 作业结果 | `pages/result/index` |
| 作业历史 | `pages/history/index` |
| 错题本 | `pages/wrong-book/list` / `detail` |

## 本地演示（独立目录 + 8080）

演示与开发**端口分离**：

| 环境 | 端口 | 位置 |
|------|------|------|
| 开发 | **5178** | 源码 `dotnet run --launch-profile http` |
| 演示 | **8080** | `deploy/demo/`（`scripts/publish-demo.ps1`） |

公网：`https://api.example.com` → 本机 **8080**。

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish-demo.ps1 -Start
# 或双击 start-demo.bat
```

小程序上传体验版**必须**用正式域名构建，见 `docs/RELEASE_CHECKLIST.md`：

```powershell
cd frontend
npm run build:mp-weixin:release
```

## 用户手册（说明书 / SOP）

面向家长与演示人员的产品文档在独立目录：

- `用户手册/01-产品功能说明书.md`
- `用户手册/02-操作SOP.md`
- `用户手册/03-快速参考卡.md`
- `用户手册/04-用户操作手册.md`

## 相关文档

- `docs/RELEASE_CHECKLIST.md` — **每次发布检查清单（端口 / 域名）**
- `deploy/demo/README.md` — 演示独立部署目录
- `docs/DEMO_DEPLOY.md` — 演示环境说明
- `docs/PROJECT_TEST_REPORT.md` — 后端测试报告
- `docs/API.md` — API 清单
- `docs/WECHAT_SETUP.md` — 微信接入与合法域名与合法域名


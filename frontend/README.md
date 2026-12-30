# 前端 · uni-app

Vue3 + TypeScript。目标端：微信小程序 / H5 / App / 鸿蒙（同仓编译）。

## 启动

需先启动后端 API（`../backend`，端口 5178）。

```powershell
npm install
npm run dev:h5          # http://localhost:5173 ，/api 代理到 5178
npm run dev:mp-weixin   # 输出 dist/dev/mp-weixin ，用微信开发者工具打开
```

## 目录

```text
src/
  api/           # 后端接口封装
  pages/         # 上传 / 进度 / 结果 / 历史 / 错题本
  utils/request.ts
  config.ts      # API 地址（小程序请改成局域网 IP）
```


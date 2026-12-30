<template>
  <view class="page">
    <scroll-view scroll-y class="scroll">
      <text class="h1">使用帮助</text>
      <text class="lead">课业助手：拍作业 → 自动分析错因 → 问 AI / 练类似题 → 家长看学情。</text>

      <text class="h2">一、登录与建档</text>
      <text class="p">1. 打开小程序，勾选《用户协议》《隐私政策》《免责声明》。</text>
      <text class="p">2. 可用微信一键登录，或手机号 / 邮箱 / 账号密码登录。</text>
      <text class="p">3. 首次进入请填写孩子昵称与年级；每位账号绑定 1 个孩子。</text>
      <text class="p">4. 按提示关注公众号后，可通过公众号接收作业分析进度与结果提醒。</text>

      <text class="h2">二、底部三个入口</text>
      <text class="p">· 首页：拍作业、看今日额度、查看正在分析的任务与最近作业。</text>
      <text class="p">· 应用：错题本、靶向训练、作业历史、家长学情。</text>
      <text class="p">· 我的：孩子档案、AI 模型、设置与退出登录。</text>

      <text class="h2">三、拍作业并查看分析</text>
      <text class="p">1. 在首页点击拍照或从相册选择清晰卷面（尽量拍正、少反光）。</text>
      <text class="p">2. 提交后进入「分析中」，一般约需 2～3 分钟；可先离开，回来后看进度。</text>
      <text class="p">3. 点进某一题可看解题步骤、问 AI 老师，或「练类似题」做巩固。</text>
      <text class="p">4. 平台每日分析次数有限；高峰时可能提示稍后再试。配置个人模型（云端 API，非手机本地安装）后可不限平台次数。</text>

      <text class="h2">四、错题本与训练</text>
      <text class="p">· 应用 → 错题本：集中查看错题，可继续问 AI 或练类似题。</text>
      <text class="p">· 练类似题：按原题考点与难度生成变式（含规律/拓展题），完成训练后可看解析。</text>
      <text class="p">· 应用 → 作业历史：回看以往分析结果。</text>

      <text class="h2">五、家长学情</text>
      <text class="p">应用 → 家长学情：查看本周完成情况、薄弱点等辅助数据（非学校官方评价）。</text>

      <text class="h2">六、设置常用项</text>
      <text class="p">· 我的 / 设置 → 孩子档案：修改昵称、年级。</text>
      <text class="p">· 设置 → AI 模型：填写云端供应商的 API Key（不是在手机里安装大模型）。</text>
      <text class="p">· 设置 → 关注公众号：接收分析进度与学情相关提醒。</text>

      <text class="h2">七、常见问题</text>
      <text class="p">Q：提示排队较满 / 暂时无法提交？</text>
      <text class="p">A：平台同时分析人数有限，约 1 分钟后再试；或配置个人模型走自己的云端额度。</text>
      <text class="p">Q：个人模型是装在手机上吗？</text>
      <text class="p">A：不是。是把 DeepSeek 等云端 API Key 配到设置里，由我们的服务器代为调用。</text>
      <text class="p">Q：分析很慢或失败？</text>
      <text class="p">A：单次约 2～3 分钟属正常；请检查网络与卷面清晰度，或到作业历史查看状态。</text>
      <text class="p">Q：作答显示「未识别成功」？</text>
      <text class="p">A：手写过淡、被红笔遮挡或模糊时，系统不会猜测答案，请对照原图或重新拍摄。</text>
      <text class="p">Q：图形被裁不全？</text>
      <text class="p">A：可点原题截图放大查看；重新分析时系统会尽量框完整图形。</text>
      <text class="p">Q：如何换账号？</text>
      <text class="p">A：设置 → 切换账号 / 退出登录，再重新登录。</text>

      <text class="foot">如仍有问题，请联系学校管理员或产品支持。</text>
    </scroll-view>
  </view>
</template>

<script setup lang="ts">
// 使用帮助（静态文案）
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f8fafc;
}
.scroll {
  height: 100vh;
  padding: 32rpx 36rpx 80rpx;
  box-sizing: border-box;
}
.h1 {
  display: block;
  font-size: 40rpx;
  font-weight: 800;
  color: #0f172a;
  margin-bottom: 12rpx;
}
.lead {
  display: block;
  font-size: 26rpx;
  color: #64748b;
  line-height: 1.55;
  margin-bottom: 36rpx;
}
.h2 {
  display: block;
  margin-top: 28rpx;
  margin-bottom: 12rpx;
  font-size: 30rpx;
  font-weight: 700;
  color: #1e293b;
}
.p {
  display: block;
  font-size: 26rpx;
  color: #334155;
  line-height: 1.65;
  margin-bottom: 10rpx;
}
.foot {
  display: block;
  margin-top: 48rpx;
  padding-bottom: 40rpx;
  font-size: 24rpx;
  color: #94a3b8;
  line-height: 1.5;
}
</style>

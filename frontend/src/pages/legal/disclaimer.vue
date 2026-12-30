<template>
  <scroll-view scroll-y class="page">
    <text class="h1">课业助手免责声明</text>
    <text class="p">更新日期：2026-07-16</text>
    <text class="p">
      在使用「课业助手」（含作业拍照分析、错因诊断、靶向训练、AI 老师讲解、家长学情等功能）前，请仔细阅读本声明。继续登录或使用本产品，即视为您（及未成年学生的监护人）已知悉并同意下列全部内容。
    </text>

    <text class="h2">一、产品性质</text>
    <text class="p">
      本产品为家庭课业学习辅助工具，由人工智能与算法提供分析、讲解与练习建议，不能替代学校教师授课、书面批改或正式考试评判，也不构成任何形式的成绩承诺或升学保证。
    </text>

    <text class="h2">二、分析结果与判题</text>
    <text class="p">
      1. 系统对作业图片的切题、识别、对错判断、错因归类与解题步骤，可能受拍照清晰度、卷面潦草、涂改、遮挡、版式复杂、多题粘连等因素影响而出现偏差或遗漏。
    </text>
    <text class="p">
      2. 证明题、开放题、过程题等主观题型，系统可能仅提供参考性意见；部分场景需您自行确认对错，最终学习判断请以任课教师与教材为准。
    </text>
    <text class="p">
      3. 请在监护人指导下核对分析结果。若发现误判，请以学校批改、标准答案或教师意见为准，并可重新拍摄清晰卷面后再次分析。
    </text>

    <text class="h2">三、AI 讲解与靶向训练</text>
    <text class="p">
      AI 老师的对话讲解、提示与变式练习题目，仅供启发思路与巩固练习，可能存在表述不严谨、难度不适配或与校本进度不一致等情况。监护人应合理安排使用时长与练习量，避免将本产品当作唯一学习途径。
    </text>

    <text class="h2">四、家长学情与统计</text>
    <text class="p">
      家长中心展示的本周学情、薄弱点、完成率等数据，基于本产品内的作业与训练记录汇总生成，属于辅助观察信息，不代表学校官方评价，也不构成对孩子能力或未来成绩的鉴定。
    </text>

    <text class="h2">五、数据与第三方服务</text>
    <text class="p">
      1. 您上传的作业图片、语音（如开通）及学习记录，将用于提供本服务；请勿上传含他人隐私、不宜公开或与学习无关的内容。
    </text>
    <text class="p">
      2. 分析与讲解可能调用第三方大模型或云服务。因网络故障、第三方限额、服务变更、维护升级等导致的延迟、失败或暂时不可用，我们将尽力处理，但对由此产生的间接损失不作承诺。
    </text>
    <text class="p">
      3. 每日分析次数等使用额度以产品内展示为准；超额、失败重试等规则以届时产品说明为准。
    </text>

    <text class="h2">六、未成年人使用</text>
    <text class="p">
      本产品主要服务未成年人家庭学习场景。请由监护人注册、管理账号并陪同指导下使用；监护人应确认同意相关信息处理，并对孩子使用本产品的行为与决策承担责任。
    </text>

    <text class="h2">七、责任限制</text>
    <text class="p">
      在法律允许的范围内，因使用或无法使用本服务（包括但不限于识别错误、建议不当、训练题错误、通知未送达、数据同步延迟等）所导致的任何间接、附带或后果性损失，本产品运营方不承担责任。法定不可免除的责任除外。
    </text>

    <text class="h2">八、声明更新</text>
    <text class="p">
      我们可能根据业务调整更新本声明，更新后通过产品页面公示。若您不同意更新内容，请停止使用；继续使用即视为接受修订后的声明。更多约定见《用户协议》与《隐私政策》。
    </text>
  </scroll-view>
</template>

<style scoped>
.page {
  height: 100vh;
  padding: 32rpx 40rpx 80rpx;
  box-sizing: border-box;
  background: #fff;
}
.h1 {
  display: block;
  font-size: 36rpx;
  font-weight: 700;
  color: #0f172a;
  margin-bottom: 12rpx;
}
.h2 {
  display: block;
  margin-top: 28rpx;
  font-size: 30rpx;
  font-weight: 600;
  color: #1e293b;
}
.p {
  display: block;
  margin-top: 12rpx;
  font-size: 26rpx;
  color: #475569;
  line-height: 1.7;
}
</style>

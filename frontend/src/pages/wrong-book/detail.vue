<template>
  <view class="page" v-if="detail">
    <view class="tags">
      <text class="tag pending">{{ detail.reviewStatusName }}</text>
      <text class="tag kp">{{ detail.homework.subject }}</text>
    </view>

    <view class="preview">
      <text class="label">题目</text>
      <CachedImage
        v-if="detail.question.cropImageUrl"
        img-class="diagram"
        :src="detail.question.cropImageUrl"
        mode="widthFix"
        preview
      />
      <MathText :text="detail.question.stem" />
    </view>

    <view class="card">
      <text class="label">正确答案</text>
      <MathText :text="detail.question.standardAnswer || '—'" />
    </view>

    <view v-if="detail.question.diagnosis" class="card danger">
      <text class="label strong">错因</text>
      <text class="tag-line">{{ detail.question.diagnosis.errorTypeName }}</text>
      <view class="diag">
        <MathText :text="detail.question.diagnosis.summary" />
      </view>
    </view>

    <view v-if="sol" class="card">
      <text class="label strong">解题步骤</text>
      <view v-if="sol.setup" class="block">
        <text class="step-title">设未知数</text>
        <MathText :text="sol.setup" />
      </view>
      <view v-for="s in sol.steps" :key="s.stepNo" class="block">
        <text class="step-title">{{ s.stepNo }}. {{ s.title }}</text>
        <MathText v-if="s.content" :text="s.content" />
        <MathText v-if="s.formula" :text="s.formula" block />
      </view>
      <view v-if="sol.finalFormula" class="block">
        <text class="step-title">结论</text>
        <MathText :text="sol.finalFormula" block />
      </view>
      <view v-if="sol.explanation" class="block">
        <text class="step-title">讲解</text>
        <MathText :text="sol.explanation" />
      </view>
    </view>

    <view class="actions">
      <button class="btn outline" @click="mark(1)">已复习</button>
      <button class="btn primary" @click="mark(2)">已掌握</button>
    </view>
  </view>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { onLoad } from '@dcloudio/uni-app'
import MathText from '@/components/MathText.vue'
import CachedImage from '@/components/CachedImage.vue'
import { getWrongQuestionDetail, updateWrongReview, type WrongQuestionDetail } from '@/api/wrongQuestions'

const detail = ref<WrongQuestionDetail | null>(null)
const id = ref(0)
const sol = computed(() => detail.value?.question.solution || detail.value?.question.diagnosis?.solution)

onLoad((q) => {
  id.value = Number(q?.id || 0)
  load()
})

async function load() {
  if (!id.value) return
  try {
    detail.value = await getWrongQuestionDetail(id.value)
  } catch (e: any) {
    uni.showToast({ title: e?.message || '加载失败', icon: 'none' })
  }
}

async function mark(status: 1 | 2) {
  try {
    await updateWrongReview(id.value, status)
    uni.showToast({ title: '已更新', icon: 'success' })
    load()
  } catch (e: any) {
    uni.showToast({ title: e?.message || '失败', icon: 'none' })
  }
}
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f8fafc;
  padding: 24rpx 32rpx 80rpx;
}
.tags {
  display: flex;
  gap: 12rpx;
  margin-bottom: 20rpx;
}
.tag {
  font-size: 22rpx;
  padding: 6rpx 16rpx;
  border-radius: 8rpx;
}
.tag.pending {
  background: #fef3c7;
  color: #d97706;
}
.tag.kp {
  background: #dbeafe;
  color: #2563eb;
}
.preview {
  background: #f1f5f9;
  border-radius: 16rpx;
  padding: 24rpx;
  margin-bottom: 20rpx;
}
:deep(.diagram) {
  display: block;
  width: 100%;
  margin: 12rpx 0 20rpx;
  border-radius: 12rpx;
  background: #fff;
}
.card {
  background: #fff;
  border-radius: 24rpx;
  padding: 28rpx;
  margin-bottom: 20rpx;
}
.card.danger {
  border-left: 6rpx solid #dc2626;
}
.label {
  display: block;
  font-size: 24rpx;
  color: #64748b;
  margin-bottom: 12rpx;
}
.label.strong {
  font-weight: 600;
  color: #1e293b;
  font-size: 28rpx;
}
.tag-line {
  display: block;
  font-size: 24rpx;
  color: #dc2626;
  margin-bottom: 8rpx;
}
.diag {
  font-size: 28rpx;
  color: #1e293b;
  line-height: 1.6;
}
.block {
  margin-top: 20rpx;
}
.step-title {
  display: block;
  font-weight: 600;
  margin-bottom: 8rpx;
  color: #1e293b;
}
.actions {
  display: flex;
  gap: 16rpx;
}
.btn {
  flex: 1;
  border-radius: 24rpx;
  font-weight: 600;
}
.btn.primary {
  background: #2563eb;
  color: #fff;
}
.btn.outline {
  background: #fff;
  color: #2563eb;
  border: 2rpx solid #2563eb;
}
</style>

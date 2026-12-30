<template>
  <view v-if="visible" class="mask" @click="onCancel">
    <view class="sheet" @click.stop>
      <text class="sheet-title">选择训练题型</text>
      <text class="sheet-desc">将按所选题型生成 5 道巩固练习</text>

      <view class="opt" :class="{ on: allSelected }" @click="toggleAll">
        <text class="check">{{ allSelected ? '✓' : '' }}</text>
        <text class="opt-label">全部题型</text>
      </view>

      <view
        v-for="t in typeOptions"
        :key="t.value"
        class="opt"
        :class="{ on: selected.includes(t.value) }"
        @click="toggle(t.value)"
      >
        <text class="check">{{ selected.includes(t.value) ? '✓' : '' }}</text>
        <text class="opt-label">{{ t.label }}</text>
      </view>

      <view class="actions">
        <button class="btn ghost" @click="onCancel">取消</button>
        <button class="btn primary" @click="onConfirm">开始训练</button>
      </view>
    </view>
  </view>
</template>

<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { TRAIN_TYPE_OPTIONS } from '@/api/training'

const props = defineProps<{
  modelValue: boolean
  /** 预勾选，默认全部 */
  initialTypes?: number[]
}>()

const emit = defineEmits<{
  (e: 'update:modelValue', v: boolean): void
  (e: 'confirm', types: number[]): void
}>()

const typeOptions = TRAIN_TYPE_OPTIONS
const selected = ref<number[]>([1, 2, 3, 4])

const visible = computed({
  get: () => props.modelValue,
  set: (v: boolean) => emit('update:modelValue', v),
})

const allSelected = computed(
  () => typeOptions.every((t) => selected.value.includes(t.value)),
)

watch(
  () => props.modelValue,
  (open) => {
    if (open) {
      selected.value =
        props.initialTypes && props.initialTypes.length
          ? [...props.initialTypes]
          : [1, 2, 3, 4]
    }
  },
)

function toggleAll() {
  selected.value = allSelected.value ? [] : [1, 2, 3, 4]
}

function toggle(v: number) {
  if (selected.value.includes(v)) {
    selected.value = selected.value.filter((x) => x !== v)
  } else {
    selected.value = [...selected.value, v]
  }
}

function onCancel() {
  visible.value = false
}

function onConfirm() {
  if (!selected.value.length) {
    uni.showToast({ title: '请至少选择一种题型', icon: 'none' })
    return
  }
  emit('confirm', selected.value.slice())
  visible.value = false
}
</script>

<style scoped>
.mask {
  position: fixed;
  inset: 0;
  background: rgba(15, 23, 42, 0.45);
  z-index: 1000;
  display: flex;
  align-items: flex-end;
  justify-content: center;
}
.sheet {
  width: 100%;
  background: #fff;
  border-radius: 28rpx 28rpx 0 0;
  padding: 36rpx 32rpx calc(36rpx + env(safe-area-inset-bottom));
  box-sizing: border-box;
}
.sheet-title {
  display: block;
  font-size: 34rpx;
  font-weight: 700;
  color: #1e293b;
}
.sheet-desc {
  display: block;
  margin: 8rpx 0 28rpx;
  font-size: 24rpx;
  color: #64748b;
}
.opt {
  display: flex;
  align-items: center;
  gap: 16rpx;
  padding: 22rpx 20rpx;
  margin-bottom: 12rpx;
  border-radius: 16rpx;
  background: #f8fafc;
  border: 2rpx solid #e2e8f0;
}
.opt.on {
  background: #eff6ff;
  border-color: #2563eb;
}
.check {
  width: 40rpx;
  height: 40rpx;
  border-radius: 10rpx;
  background: #fff;
  border: 2rpx solid #cbd5e1;
  text-align: center;
  line-height: 40rpx;
  font-size: 24rpx;
  color: #2563eb;
  font-weight: 700;
}
.opt.on .check {
  background: #2563eb;
  border-color: #2563eb;
  color: #fff;
}
.opt-label {
  font-size: 30rpx;
  color: #1e293b;
  font-weight: 500;
}
.actions {
  display: flex;
  gap: 16rpx;
  margin-top: 28rpx;
}
.btn {
  flex: 1;
  border-radius: 24rpx;
  font-size: 30rpx;
  font-weight: 600;
  line-height: 2.4;
}
.btn.primary {
  background: #2563eb;
  color: #fff;
}
.btn.ghost {
  background: #f1f5f9;
  color: #475569;
}
</style>

<template>
  <!-- #ifdef H5 -->
  <view class="math" :class="{ block }" v-html="h5Html" />
  <!-- #endif -->
  <!-- #ifndef H5 -->
  <view class="math" :class="{ block }">
    <text selectable user-select>{{ plainText }}</text>
  </view>
  <!-- #endif -->
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { mathToPlain, wrapBareLatex } from '@/utils/mathDisplay'
// #ifdef H5
import katex from 'katex'
import 'katex/dist/katex.min.css'
// #endif

const props = withDefaults(
  defineProps<{
    text?: string | null
    block?: boolean
  }>(),
  { text: '', block: false },
)

/** 小程序：统一可读化（内部已处理 \\pi / \\cdot / \\text / 分数等） */
const plainText = computed(() => {
  const raw = props.text ?? ''
  if (!raw) return ''
  try {
    return mathToPlain(raw) || raw
  } catch {
    return raw
  }
})

// #ifdef H5
const h5Html = computed(() => {
  const raw = props.text || ''
  if (!raw) return ''

  const escapeHtml = (t: string) =>
    t.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')

  const renderSeg = (body: string, displayMode: boolean) => {
    try {
      return katex.renderToString(body.trim(), {
        throwOnError: false,
        displayMode,
        strict: 'ignore',
      })
    } catch {
      return `<span class="formula">${escapeHtml(mathToPlain(body))}</span>`
    }
  }

  const prepared = wrapBareLatex(raw)
  const parts = prepared.split(/(\$\$[\s\S]+?\$\$|\$[^$\n]+?\$)/g)
  const hasDelimited = parts.some((p) => p.startsWith('$'))

  if (hasDelimited) {
    return parts
      .map((part) => {
        if (part.startsWith('$$') && part.endsWith('$$'))
          return renderSeg(part.slice(2, -2), true)
        if (part.startsWith('$') && part.endsWith('$'))
          return renderSeg(part.slice(1, -1), false)
        return escapeHtml(part).replace(/\n/g, '<br/>')
      })
      .join('')
  }

  if (/\\[a-zA-Z]/.test(prepared)) {
    try {
      return katex.renderToString(prepared.replace(/\$/g, '').trim(), {
        throwOnError: false,
        displayMode: props.block,
        strict: 'ignore',
      })
    } catch {
      return escapeHtml(mathToPlain(prepared)).replace(/\n/g, '<br/>')
    }
  }

  return escapeHtml(mathToPlain(prepared) || prepared).replace(/\n/g, '<br/>')
})
// #endif
</script>

<style scoped>
.math {
  font-size: 28rpx;
  color: inherit;
  line-height: 1.75;
  word-break: break-word;
  white-space: pre-wrap;
}
.math.block {
  display: block;
  width: 100%;
  margin-top: 12rpx;
  padding: 20rpx 22rpx;
  background: #eff6ff;
  border-radius: 12rpx;
  color: #1e3a8a;
  box-sizing: border-box;
  overflow-x: auto;
  font-family: 'Times New Roman', 'Songti SC', 'STSong', serif;
}
</style>

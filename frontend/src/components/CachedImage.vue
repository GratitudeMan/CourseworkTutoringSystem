<template>
  <view class="cached-image-wrap" @click="onClick">
    <image
      v-if="displaySrc && !failed"
      :class="imgClass"
      :src="displaySrc"
      :mode="mode"
      :show-menu-by-longpress="showMenuByLongpress"
      :lazy-load="lazyLoad"
      @error="onError"
      @load="onLoad"
    />
    <view v-else-if="loading" :class="missClass">
      <text class="cached-image-hint">图片加载中…</text>
    </view>
    <view v-else-if="showMiss || failed" :class="missClass">
      <text class="cached-image-hint">{{ missText }}</text>
    </view>
  </view>
</template>

<script setup lang="ts">
import { ref, watch } from 'vue'
import { loadMediaForDisplay } from '@/utils/loadMedia'
import { removeCachedImage } from '@/utils/imageCache'

const props = withDefaults(
  defineProps<{
    /** ossKey、/uploads/... 或完整 URL */
    src?: string | null
    mode?: string
    imgClass?: string
    missClass?: string
    missText?: string
    showMiss?: boolean
    showMenuByLongpress?: boolean
    lazyLoad?: boolean
    preview?: boolean
  }>(),
  {
    src: '',
    mode: 'widthFix',
    imgClass: 'cached-image',
    missClass: 'cached-image-miss',
    missText: '图片加载失败，点击重试',
    showMiss: false,
    showMenuByLongpress: false,
    lazyLoad: false,
    preview: false,
  },
)

const emit = defineEmits<{
  load: []
  error: []
  click: []
}>()

const displaySrc = ref('')
const loading = ref(false)
const failed = ref(false)

async function reload(path?: string | null) {
  displaySrc.value = ''
  failed.value = false
  if (!path) {
    loading.value = false
    return
  }
  loading.value = true
  try {
    const local = await loadMediaForDisplay(path)
    displaySrc.value = local
    if (!local) failed.value = true
  } catch {
    failed.value = true
  } finally {
    loading.value = false
  }
}

watch(
  () => props.src,
  (path) => {
    void reload(path)
  },
  { immediate: true },
)

function onLoad() {
  failed.value = false
  emit('load')
}

function onError() {
  failed.value = true
  removeCachedImage(props.src)
  emit('error')
}

function dataUrlToTempFile(dataUrl: string): Promise<string> {
  return new Promise((resolve, reject) => {
    const m = /^data:image\/([\w+.-]+);base64,(.+)$/i.exec(dataUrl)
    if (!m) {
      reject(new Error('unsupported data url'))
      return
    }
    let ext = (m[1] || 'png').toLowerCase()
    if (ext === 'jpeg') ext = 'jpg'
    if (ext.includes('svg')) {
      reject(new Error('svg preview unsupported'))
      return
    }
    const base64 = m[2]
    const fs = uni.getFileSystemManager()
    const wxEnv = (globalThis as { wx?: { env?: { USER_DATA_PATH?: string } } }).wx?.env
    const root = wxEnv?.USER_DATA_PATH
    if (!root) {
      reject(new Error('no USER_DATA_PATH'))
      return
    }
    const filePath = `${root}/preview_${Date.now()}.${ext}`
    fs.writeFile({
      filePath,
      data: base64,
      encoding: 'base64',
      success: () => resolve(filePath),
      fail: (err) => reject(err),
    })
  })
}

async function onClick() {
  emit('click')
  if (!props.preview) return

  if (loading.value) {
    uni.showToast({ title: '示意图加载中…', icon: 'none' })
    return
  }

  if (failed.value || !displaySrc.value) {
    if (props.src) {
      await reload(props.src)
      if (failed.value || !displaySrc.value) {
        uni.showToast({ title: '示意图加载失败', icon: 'none' })
        return
      }
    } else {
      uni.showToast({ title: '暂无示意图', icon: 'none' })
      return
    }
  }

  let src = displaySrc.value
  if (src.startsWith('data:')) {
    try {
      src = await dataUrlToTempFile(src)
    } catch {
      uni.showToast({ title: '暂无法放大预览', icon: 'none' })
      return
    }
  }

  uni.previewImage({
    urls: [src],
    current: src,
    fail: () => uni.showToast({ title: '无法打开示意图', icon: 'none' }),
  })
}
</script>

<style scoped>
.cached-image-wrap {
  width: 100%;
}
.cached-image-hint {
  font-size: 24rpx;
  color: #8a93a3;
}
.cached-image-miss {
  min-height: 120rpx;
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 24rpx;
  background: #f1f5f9;
  border-radius: 12rpx;
}
</style>

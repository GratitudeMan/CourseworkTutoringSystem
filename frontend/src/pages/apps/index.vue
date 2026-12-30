<template>
  <view class="page">
    <text class="hint">点击右上角星标，可将应用收藏到首页</text>
    <view class="grid">
      <view v-for="app in apps" :key="app.id" class="tile" @click="go(app.url)">
        <view
          class="star"
          :class="{ on: favMap[app.id] }"
          @click.stop="onToggleFav(app.id)"
        >
          {{ favMap[app.id] ? '★' : '☆' }}
        </view>
        <view class="icon-wrap">
          <image class="icon" :src="app.icon" mode="aspectFit" />
        </view>
        <text class="title">{{ app.title }}</text>
        <text class="meta">{{ app.meta }}</text>
      </view>
    </view>
  </view>
</template>

<script setup lang="ts">
import { reactive } from 'vue'
import { onShow } from '@dcloudio/uni-app'
import { goLoginPage, hasValidToken } from '@/utils/auth'
import { APP_CATALOG } from '@/utils/appCatalog'
import { isFavorite, listFavoriteIds, toggleFavorite } from '@/utils/favorites'

const apps = APP_CATALOG
const favMap = reactive<Record<string, boolean>>({})

function refreshFav() {
  const ids = new Set(listFavoriteIds())
  for (const app of apps) {
    favMap[app.id] = ids.has(app.id)
  }
}

onShow(() => {
  if (!hasValidToken()) {
    goLoginPage()
    return
  }
  refreshFav()
})

function go(url: string) {
  uni.navigateTo({ url })
}

function onToggleFav(appId: string) {
  const r = toggleFavorite(appId)
  favMap[appId] = r.favorited || isFavorite(appId)
  uni.showToast({
    title: favMap[appId] ? '已添加到首页收藏' : '已取消收藏',
    icon: 'none',
  })
}
</script>

<style scoped>
.page {
  min-height: 100vh;
  background: #f5f7fb;
  padding: 20rpx 28rpx calc(40rpx + env(safe-area-inset-bottom));
  box-sizing: border-box;
}
.hint {
  display: block;
  margin: 0 4rpx 20rpx;
  font-size: 24rpx;
  color: #8b95a8;
}
.grid {
  display: flex;
  flex-wrap: wrap;
  justify-content: space-between;
  row-gap: 20rpx;
}
.tile {
  position: relative;
  width: calc(50% - 10rpx);
  background: #fff;
  border-radius: 24rpx;
  padding: 44rpx 20rpx 40rpx;
  box-sizing: border-box;
  display: flex;
  flex-direction: column;
  align-items: center;
  box-shadow: 0 2rpx 16rpx rgba(15, 23, 42, 0.04);
}
.star {
  position: absolute;
  top: 16rpx;
  right: 18rpx;
  width: 48rpx;
  height: 48rpx;
  border-radius: 50%;
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 30rpx;
  color: #c5cad3;
  background: #f5f7fb;
  z-index: 2;
}
.star.on {
  color: #f59e0b;
  background: #fffbeb;
}
.icon-wrap {
  width: 88rpx;
  height: 88rpx;
  border-radius: 50%;
  background: #eff6ff;
  display: flex;
  align-items: center;
  justify-content: center;
  margin-bottom: 22rpx;
}
.icon {
  width: 44rpx;
  height: 44rpx;
}
.title {
  font-size: 32rpx;
  font-weight: 700;
  color: #111827;
  text-align: center;
}
.meta {
  margin-top: 10rpx;
  font-size: 22rpx;
  color: #8b95a8;
  text-align: center;
  line-height: 1.45;
  padding: 0 4rpx;
}
</style>

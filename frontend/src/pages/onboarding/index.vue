<template>

  <view class="page">

    <view class="header">

      <text class="title">{{ isEdit ? '编辑孩子档案' : '欢迎使用课业助手' }}</text>

      <text class="desc">{{ isEdit ? '可随时修改昵称、年级与学期' : '先为孩子创建一个学习档案' }}</text>

    </view>



    <view class="section">

      <view class="field">

        <text class="flabel">孩子昵称</text>

        <input

          v-model="nickName"

          class="input"

          maxlength="20"

          placeholder="如：小明"

        />

      </view>



      <view class="field">

        <text class="flabel">当前年级</text>

        <picker mode="selector" :range="gradeLabels" :value="gradeIndex" @change="onGradePick">

          <view class="picker-row">

            <text :class="['picker-val', grade ? '' : 'placeholder']">

              {{ grade ? gradeLabel(grade) : '请选择年级' }}

            </text>

            <text class="picker-arrow">›</text>

          </view>

        </picker>

      </view>



      <view class="field">

        <text class="flabel">学期</text>

        <picker mode="selector" :range="semesterLabels" :value="semesterIndex" @change="onSemesterPick">

          <view class="picker-row">

            <text class="picker-val">{{ semesterLabel(semester) }}</text>

            <text class="picker-arrow">›</text>

          </view>

        </picker>

        <text class="hint">已按当前日期自动识别为「{{ autoSemesterLabel }}」，可手动调整</text>

      </view>



      <view class="tip-card">

        <text class="tip">仅支持 1 个孩子。年级范围：小学三年级～初中三年级。</text>

      </view>



      <button class="btn-primary" :loading="saving" @click="submit">

        {{ isEdit ? '保存' : '开始使用' }}

      </button>

      <button v-if="isEdit" class="btn-ghost" @click="goBack">取消</button>

    </view>

  </view>

</template>



<script setup lang="ts">

import { computed, ref } from 'vue'

import { onLoad } from '@dcloudio/uni-app'

import { getStudentMe, updateStudentMe } from '@/api/students'

import { ensureLogin } from '@/utils/auth'

import { goHomeTab } from '@/utils/nav'

import {

  GRADE_OPTIONS,

  SEMESTER_OPTIONS,

  detectSemester,

  gradeLabel,

  semesterLabel,

  setLocalProfileReady,

  syncProfileGate,

} from '@/utils/studentProfile'



const gradeLabels = GRADE_OPTIONS.map((g) => g.label)

const semesterLabels = SEMESTER_OPTIONS.map((s) => s.label)



const nickName = ref('')

const grade = ref(5)

const semester = ref<1 | 2>(detectSemester())

const saving = ref(false)

const isEdit = ref(false)



const autoSemester = detectSemester()

const autoSemesterLabel = semesterLabel(autoSemester)



const gradeIndex = computed(() => {

  const i = GRADE_OPTIONS.findIndex((g) => g.value === grade.value)

  return i >= 0 ? i : 2

})



const semesterIndex = computed(() => (semester.value === 2 ? 1 : 0))



function onGradePick(e: { detail: { value: string } }) {

  const i = Number(e.detail.value)

  const opt = GRADE_OPTIONS[i]

  if (opt) grade.value = opt.value

}



function onSemesterPick(e: { detail: { value: string } }) {

  const i = Number(e.detail.value)

  const opt = SEMESTER_OPTIONS[i]

  if (opt) semester.value = opt.value as 1 | 2

}



onLoad(async (q) => {

  isEdit.value = q?.mode === 'edit'

  semester.value = detectSemester()

  try {

    await ensureLogin()

    const me = await getStudentMe().catch(() => null)

    if (me?.nickName) nickName.value = me.nickName

    if (me && me.grade >= 3 && me.grade <= 9) grade.value = me.grade

    else if (me && me.grade >= 1 && me.grade <= 2) grade.value = 3

    if (me?.semester === 1 || me?.semester === 2) {

      semester.value = me.semester as 1 | 2

    } else {

      semester.value = detectSemester()

    }

    if (!isEdit.value && syncProfileGate(me)) {

      goHomeTab()

    }

  } catch {

    // 新建/拉失败时保留默认值

  }

})



async function submit() {

  const name = nickName.value.trim()

  if (!name) {

    uni.showToast({ title: '请填写昵称', icon: 'none' })

    return

  }

  if (!grade.value || grade.value < 3 || grade.value > 9) {

    uni.showToast({ title: '请选择年级', icon: 'none' })

    return

  }

  saving.value = true

  try {

    await ensureLogin()

    await updateStudentMe(name, grade.value, semester.value)

    // 新建学生后刷新 JWT 中的 student_id

    await ensureLogin(true)

    setLocalProfileReady(true)

    uni.showToast({ title: isEdit.value ? '已保存' : '建档成功', icon: 'success' })

    setTimeout(() => {

      if (isEdit.value) {

        uni.navigateBack({ fail: () => goHomeTab() })

      } else {

        goHomeTab()

      }

    }, 400)

  } catch (e: any) {

    uni.showToast({ title: e?.message || '保存失败', icon: 'none' })

  } finally {

    saving.value = false

  }

}



function goBack() {

  uni.navigateBack({ fail: () => goHomeTab() })

}

</script>



<style scoped>

.page {

  min-height: 100vh;

  background: #f8fafc;

  padding-bottom: 48rpx;

}

.header {

  padding: 48rpx 40rpx 16rpx;

}

.title {

  display: block;

  font-size: 44rpx;

  font-weight: 700;

  color: #0f172a;

}

.desc {

  display: block;

  margin-top: 12rpx;

  font-size: 28rpx;

  color: #64748b;

}

.section {

  padding: 16rpx 32rpx 0;

}

.field {

  margin-bottom: 32rpx;

}

.flabel {

  display: block;

  margin-bottom: 14rpx;

  font-size: 26rpx;

  font-weight: 600;

  color: #475569;

}

.input {

  background: #fff;

  border-radius: 16rpx;

  padding: 24rpx 28rpx;

  font-size: 30rpx;

  border: 2rpx solid #e2e8f0;

}

.picker-row {

  display: flex;

  align-items: center;

  justify-content: space-between;

  background: #fff;

  border-radius: 16rpx;

  padding: 24rpx 28rpx;

  border: 2rpx solid #e2e8f0;

}

.picker-val {

  font-size: 30rpx;

  color: #0f172a;

}

.picker-val.placeholder {

  color: #94a3b8;

}

.picker-arrow {

  font-size: 36rpx;

  color: #94a3b8;

  line-height: 1;

}

.hint {

  display: block;

  margin-top: 12rpx;

  font-size: 22rpx;

  color: #94a3b8;

  line-height: 1.5;

}

.tip-card {

  background: #eff6ff;

  border-radius: 16rpx;

  padding: 24rpx 28rpx;

  margin-bottom: 40rpx;

}

.tip {

  font-size: 24rpx;

  line-height: 1.6;

  color: #2563eb;

}

.btn-primary {

  background: #2563eb;

  color: #fff;

  border-radius: 16rpx;

  font-size: 32rpx;

  font-weight: 600;

  border: none;

}

.btn-primary::after {

  border: none;

}

.btn-ghost {

  margin-top: 20rpx;

  background: #f1f5f9;

  color: #64748b;

  border-radius: 16rpx;

  font-size: 30rpx;

  border: none;

}

.btn-ghost::after {

  border: none;

}

</style>



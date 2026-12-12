<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue'
import { onClickOutside, useEventListener } from '@vueuse/core'
import {
  Check,
  Cloud,
  Cpu,
  Laptop,
  Route,
  Search,
  Volume2,
  X,
} from 'lucide-vue-next'
import type { AudioEngine } from '~/composables/useSliceAudio'
import type { AudioEnginePreference } from '~/utils/clientStorage'

export interface AudioVoiceOption {
  value: string
  label: string
  description?: string
}

const props = defineProps<{
  open: boolean
  anchorEl: HTMLElement | null
  enginePreference: AudioEnginePreference
  engineMode: AudioEngine
  selectedVoiceId: string
  voiceOptions: AudioVoiceOption[]
  isNearQuota: boolean
  isQuotaExhausted: boolean
  device: string | null
  persistenceAvailable: boolean
  restoredProgress: boolean
}>()

const emit = defineEmits<{
  close: []
  selectEngine: [mode: AudioEnginePreference]
  selectVoice: [voiceId: string]
}>()

const ENGINE_OPTIONS = [
  { value: 'auto', icon: Route },
  { value: 'system', icon: Volume2 },
  { value: 'cloud', icon: Cloud },
  { value: 'device', icon: Laptop },
] as const

const { t } = useI18n()

const popoverRef = ref<HTMLElement | null>(null)
const listRef = ref<HTMLElement | null>(null)
const anchorRef = computed(() => props.anchorEl)
const searchQuery = ref('')
const floatingStyle = ref<Record<string, string>>({})

const showVoicePicker = computed(() => props.engineMode !== 'device')
const showSearchFilter = computed(() => showVoicePicker.value && props.voiceOptions.length > 6)

const filteredVoices = computed(() => {
  const query = searchQuery.value.trim().toLowerCase()
  if (!query) return props.voiceOptions
  return props.voiceOptions.filter((option) => {
    const labelMatch = option.label.toLowerCase().includes(query)
    const descMatch = option.description?.toLowerCase().includes(query) ?? false
    return labelMatch || descMatch
  })
})

const deviceLabel = computed(() => {
  if (props.device === 'webgpu') return t('reader.audio_device_gpu')
  if (props.device === 'wasm') return t('reader.audio_device_cpu')
  return ''
})

const deviceHint = computed(() => {
  if (props.device === 'webgpu') return t('reader.audio_device_gpu_hint')
  if (props.device === 'wasm') return t('reader.audio_device_cpu_hint')
  return ''
})

const effectiveEngineLabel = computed(() => t('reader.audio_effective_engine', {
  engine: t(`reader.audio_engine_${props.engineMode}`),
}))

function updateFloatingPosition(): void {
  if (typeof window === 'undefined') return
  const rect = props.anchorEl?.getBoundingClientRect()
  const vw = window.innerWidth || 1024
  const vh = window.innerHeight || 768
  const popoverWidth = Math.min(366, Math.max(240, vw - 16))

  if (!rect || (rect.width === 0 && rect.height === 0)) {
    floatingStyle.value = {
      position: 'fixed',
      left: '8px',
      top: '56px',
      zIndex: '60',
    }
    return
  }

  let left = rect.left
  if (left + popoverWidth > vw - 8) {
    left = Math.max(8, vw - popoverWidth - 8)
  }
  if (left < 8) left = 8

  const spaceBelow = vh - rect.bottom
  const spaceAbove = rect.top
  const placeAbove = spaceBelow < 280 && spaceAbove > spaceBelow

  floatingStyle.value = {
    position: 'fixed',
    left: `${Math.round(left)}px`,
    top: placeAbove ? 'auto' : `${Math.round(rect.bottom + 8)}px`,
    bottom: placeAbove ? `${Math.round(vh - rect.top + 8)}px` : 'auto',
    zIndex: '60',
  }
}

function closePopover(returnFocus = false): void {
  if (!props.open) return
  emit('close')
  if (returnFocus) {
    props.anchorEl?.focus()
  }
}

function handleSelectEngine(mode: AudioEnginePreference): void {
  if (mode === 'cloud' && (props.isNearQuota || props.isQuotaExhausted)) return
  emit('selectEngine', mode)
}

function handleSelectVoice(voiceId: string): void {
  emit('selectVoice', voiceId)
  emit('close')
}

watch(
  () => props.open,
  async (isOpen) => {
    if (!isOpen) {
      searchQuery.value = ''
      return
    }
    updateFloatingPosition()
    await nextTick()
    updateFloatingPosition()
    const selectedEl = listRef.value?.querySelector('[aria-selected="true"]') as HTMLElement | null
    selectedEl?.scrollIntoView({ block: 'nearest' })
  },
)

watch(() => props.engineMode, () => {
  searchQuery.value = ''
  if (props.open) {
    void nextTick(updateFloatingPosition)
  }
})

onClickOutside(
  popoverRef,
  () => {
    closePopover(false)
  },
  { ignore: [anchorRef] },
)

const winTarget = typeof window !== 'undefined' ? window : null

useEventListener(winTarget, 'mousedown', (event: MouseEvent) => {
  if (!props.open) return
  const target = event.target as Node | null
  if (!target) return
  if (props.anchorEl?.contains(target) || popoverRef.value?.contains(target)) return
  closePopover(false)
})

useEventListener(winTarget, 'keydown', (event: KeyboardEvent) => {
  if (!props.open || event.key !== 'Escape') return
  event.preventDefault()
  event.stopPropagation()
  event.stopImmediatePropagation()
  closePopover(true)
}, { capture: true })

useEventListener(winTarget, 'resize', () => {
  if (props.open) updateFloatingPosition()
}, { passive: true })

useEventListener(winTarget, 'scroll', (event: Event) => {
  if (!props.open) return
  if (popoverRef.value?.contains(event.target as Node)) return
  updateFloatingPosition()
}, { capture: true, passive: true })
</script>

<template>
  <Teleport to="body">
    <div
      v-if="open"
      ref="popoverRef"
      role="dialog"
      :aria-label="t('reader.audio_settings_trigger')"
      :style="floatingStyle"
      class="w-[366px] max-w-[calc(100vw-1rem)] rounded-2xl border border-slate-200 dark:border-white/[0.12] bg-white dark:bg-canvas-elevated shadow-xl overflow-hidden flex flex-col"
    >
      <!-- Pinned Header: Engine Switcher & Active Status Metadata -->
      <div class="p-2.5 sm:p-3 bg-slate-50/70 dark:bg-white/[0.02] border-b border-slate-200/80 dark:border-white/[0.08] flex flex-col gap-2">
        <div class="flex items-center justify-between gap-2 min-w-0">
          <span class="text-xs font-semibold text-slate-500 dark:text-slate-400 truncate">
            {{ t('reader.audio_engine_preference') }}
          </span>
          <span
            v-if="engineMode === 'device' && device"
            class="inline-flex items-center gap-1 rounded-md border border-slate-200/80 dark:border-white/[0.1] bg-white dark:bg-white/[0.04] px-1.5 py-0.5 text-xs font-semibold text-slate-600 dark:text-slate-300 shrink-0 whitespace-nowrap"
            :title="deviceHint"
          >
            <component :is="device === 'webgpu' ? Laptop : Cpu" class="w-3 h-3" :stroke-width="2" aria-hidden="true" />
            <span>{{ deviceLabel }}</span>
          </span>
        </div>

        <div
          class="flex items-center gap-0.5 rounded-xl p-1 bg-slate-200/70 dark:bg-white/[0.06] border border-slate-200/80 dark:border-white/[0.08]"
          role="group"
          :aria-label="t('reader.audio_engine_preference')"
        >
          <button
            v-for="option in ENGINE_OPTIONS"
            :key="option.value"
            type="button"
            class="h-8 flex-auto inline-flex items-center justify-center gap-1 px-1.5 rounded-lg text-xs font-medium transition-colors shrink-0 whitespace-nowrap disabled:opacity-40 disabled:cursor-not-allowed"
            :class="enginePreference === option.value
              ? 'bg-white dark:bg-canvas-subtle text-brand-600 dark:text-brand-400 shadow-sm font-semibold'
              : 'text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-slate-200'"
            :aria-label="t(`reader.audio_engine_${option.value}`)"
            :aria-pressed="enginePreference === option.value"
            :disabled="option.value === 'cloud' && (isNearQuota || isQuotaExhausted)"
            :title="option.value === 'cloud' && (isNearQuota || isQuotaExhausted)
              ? t('reader.audio_quota_near_limit_tooltip')
              : t(`reader.audio_engine_${option.value}_hint`)"
            @click="handleSelectEngine(option.value)"
          >
            <component :is="option.icon" class="w-3 h-3 shrink-0" :stroke-width="2" aria-hidden="true" />
            <span>{{ t(`reader.audio_engine_${option.value}`) }}</span>
          </button>
        </div>

        <div
          class="flex flex-wrap items-center gap-1.5 text-xs text-slate-500 dark:text-slate-400 min-w-0"
          role="status"
          aria-live="polite"
        >
          <span class="truncate">{{ effectiveEngineLabel }}</span>
          <span
            v-if="restoredProgress"
            class="inline-flex items-center rounded-md bg-brand-500/10 text-brand-600 dark:text-brand-400 px-1.5 py-0.5 font-medium whitespace-nowrap shrink-0"
            :title="t('reader.audio_resumed_hint')"
          >
            {{ t('reader.audio_resumed') }}
          </span>
          <span
            v-if="!persistenceAvailable"
            class="inline-flex items-center rounded-md bg-amber-500/10 text-amber-700 dark:text-amber-400 px-1.5 py-0.5 font-medium whitespace-nowrap shrink-0"
            :title="t('reader.audio_persistence_unavailable')"
          >
            {{ t('reader.audio_session_only') }}
          </span>
        </div>
      </div>

      <!-- Voice Picker Body (System & Cloud) or Offline Info (Device) -->
      <template v-if="showVoicePicker">
        <!-- Sticky Search Filter when > 6 voices exist -->
        <div
          v-if="showSearchFilter"
          class="p-2 border-b border-slate-200/70 dark:border-white/[0.06] bg-white dark:bg-canvas-elevated"
        >
          <div class="relative flex items-center">
            <Search class="w-3.5 h-3.5 text-slate-400 absolute left-2.5 pointer-events-none" :stroke-width="2" aria-hidden="true" />
            <input
              v-model="searchQuery"
              type="text"
              class="w-full h-8 pl-8 pr-7 rounded-lg border border-slate-200 dark:border-white/[0.1] bg-slate-50 dark:bg-white/[0.04] text-sm text-slate-900 dark:text-slate-100 placeholder:text-slate-500 dark:placeholder:text-slate-400 focus:border-brand-500"
              :placeholder="t('reader.audio_voice_search_placeholder')"
              :aria-label="t('reader.audio_voice_search_placeholder')"
            />
            <button
              v-if="searchQuery"
              type="button"
              class="absolute right-1.5 p-1 rounded text-slate-400 hover:text-slate-600 dark:hover:text-slate-200"
              :aria-label="t('reader.audio_voice_search_clear')"
              @click="searchQuery = ''"
            >
              <X class="w-3.5 h-3.5" :stroke-width="2" />
            </button>
          </div>
        </div>

        <!-- Bounded Scrollable Voice List -->
        <div
          ref="listRef"
          role="listbox"
          :aria-label="t('reader.audio_voice_select_placeholder')"
          class="max-h-[210px] overflow-y-auto p-1.5 space-y-0.5"
        >
          <button
            v-for="option in filteredVoices"
            :key="option.value"
            type="button"
            role="option"
            :aria-selected="option.value === selectedVoiceId"
            class="w-full flex items-center justify-between gap-2 px-2.5 py-2 rounded-xl text-left transition-colors"
            :class="option.value === selectedVoiceId
              ? 'bg-brand-50 dark:bg-brand-950/40 text-brand-700 dark:text-brand-300'
              : 'text-slate-700 dark:text-slate-200 hover:bg-slate-100 dark:hover:bg-white/[0.06]'"
            @click="handleSelectVoice(option.value)"
          >
            <div class="min-w-0 flex-1">
              <div class="text-sm font-medium truncate">
                {{ option.label }}
              </div>
              <div
                v-if="option.description"
                class="text-xs text-slate-500 dark:text-slate-400 truncate"
              >
                {{ option.description }}
              </div>
            </div>
            <Check
              v-if="option.value === selectedVoiceId"
              class="w-4 h-4 shrink-0 text-brand-600 dark:text-brand-400"
              :stroke-width="2"
              aria-hidden="true"
            />
          </button>

          <div
            v-if="filteredVoices.length === 0"
            class="px-3 py-4 text-center text-sm text-slate-500 dark:text-slate-400"
          >
            {{ t('reader.audio_voice_search_empty', { query: searchQuery }) }}
          </div>
        </div>
      </template>

      <div
        v-else
        class="px-3.5 py-3 text-sm text-slate-600 dark:text-slate-300"
      >
        {{ t('reader.audio_device_voice_info') }}
      </div>
    </div>
  </Teleport>
</template>

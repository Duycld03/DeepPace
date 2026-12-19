<script setup lang="ts">
import { ref, onMounted, computed, watch } from 'vue'
import { onClickOutside } from '@vueuse/core'
import { useRouter, useRoute } from 'vue-router'
import {
  Map as MapIcon,
  CheckCircle2,
  Clock,
  ArrowRight,
  Eye,
  Award,
  BookOpen,
  ChevronDown,
  ChevronRight,
  Search,
  Compass
} from 'lucide-vue-next'
import BoardLayout from '~/components/layout/BoardLayout.vue'
import { useDailyFocusStore } from '~/stores/useDailyFocusStore'
import { useLibraryStore } from '~/stores/useLibraryStore'
import { useRoadmapViewMode } from '~/composables/useRoadmapViewMode'
import RoadmapViewSwitcher from '~/components/roadmap/RoadmapViewSwitcher.vue'
import RoadmapMindmapCanvas from '~/components/roadmap/RoadmapMindmapCanvas.vue'

const focusStore = useDailyFocusStore()
const libraryStore = useLibraryStore()
const router = useRouter()
const route = useRoute()
const { locale, t } = useI18n()
const { viewMode } = useRoadmapViewMode()

const selectedBookId = ref<string | null>(null)
const isTrackMenuOpen = ref(false)
const trackMenuRef = ref<HTMLElement | null>(null)
const isLoadingBookDetails = ref(false)

async function loadBookDetails(bookId: string) {
  isLoadingBookDetails.value = true
  try {
    await libraryStore.fetchBookById(bookId)
  } finally {
    isLoadingBookDetails.value = false
  }
}

onClickOutside(trackMenuRef, () => {
  if (isTrackMenuOpen.value) {
    isTrackMenuOpen.value = false
  }
})

onMounted(async () => {
  await focusStore.fetchTodayFocus(undefined, undefined, locale.value)

  const rawBookId = route.query.bookId
  const queryBookId = Array.isArray(rawBookId) ? rawBookId[0] : rawBookId

  if (queryBookId) {
    selectedBookId.value = queryBookId
    await loadBookDetails(queryBookId)
  } else if (focusStore.data?.pacer?.bookId) {
    selectedBookId.value = focusStore.data.pacer.bookId
    await loadBookDetails(focusStore.data.pacer.bookId)
  } else if (availableBookTracks.value.length > 0 && availableBookTracks.value[0]) {
    const defaultBookId = availableBookTracks.value[0].id
    selectedBookId.value = defaultBookId
    await loadBookDetails(defaultBookId)
  }
})

watch(
  () => focusStore.data?.pacer?.bookId,
  async (newBookId) => {
    if (newBookId && !selectedBookId.value) {
      selectedBookId.value = newBookId
      await loadBookDetails(newBookId)
    }
  }
)

async function handleSelectBookTrack(bookId: string) {
  isTrackMenuOpen.value = false
  selectedBookId.value = bookId

  if (focusStore.data?.pacer?.bookId !== bookId) {
    await focusStore.switchBook(bookId, locale.value)
  }
  await loadBookDetails(bookId)
}

const availableBookTracks = computed(() => {
  if (focusStore.data?.pacer?.availableBooks && focusStore.data.pacer.availableBooks.length > 0) {
    return focusStore.data.pacer.availableBooks
  }
  if (libraryStore.selectedBook) {
    return [
      {
        id: libraryStore.selectedBook.id,
        title: libraryStore.selectedBook.title,
        progressPercentage: libraryStore.selectedBook.progressPercentage || 0,
        totalChunks: libraryStore.selectedBook.totalChunks || 0,
        currentChunkOrder: focusStore.data?.pacer?.currentChunkOrder || 1,
        isActive: true
      }
    ]
  }
  return []
})

const currentTrackTitle = computed(() => {
  if (libraryStore.selectedBook?.title) {
    return libraryStore.selectedBook.title
  }
  if (focusStore.data?.pacer?.bookTitle) {
    return focusStore.data.pacer.bookTitle
  }
  return t('roadmap.active_book')
})

const headerTitle = computed(() => {
  return currentTrackTitle.value
})

const headerSubtitle = computed(() => {
  if (focusStore.data?.pacer?.chapterTitle) {
    return focusStore.data.pacer.chapterTitle
  }
  if (libraryStore.selectedBook?.authorOrSourceUrl) {
    return libraryStore.selectedBook.authorOrSourceUrl
  }
  return t('roadmap.active_book')
})

const metricCompletedCount = computed(() => {
  if (focusStore.data?.pacer) {
    return Math.max(0, focusStore.data.pacer.currentChunkOrder - 1)
  }
  return 0
})

const metricTotalCount = computed(() => {
  if (focusStore.data?.pacer) {
    return focusStore.data.pacer.totalChunks
  }
  return libraryStore.selectedBook?.totalChunks ?? 0
})

const metricUnitLabel = computed(() => {
  return t('roadmap.slices')
})

const metricProgressPercentage = computed(() => {
  if (focusStore.data?.pacer) {
    return focusStore.data.pacer.progressPercentage
  }
  if (metricTotalCount.value > 0) {
    return Math.round((metricCompletedCount.value / metricTotalCount.value) * 100)
  }
  return 0
})

interface ChapterSlice {
  id: string
  chunkOrder: number
  sliceTitle: string
  chapterTitle: string
  summaryMarkdown: string
  estimatedReadMinutes: number
  isCompleted: boolean
  isActiveToday: boolean
  isUpcoming: boolean
}

interface ChapterMilestone {
  chapterTitle: string
  chapterIndex: number
  slices: ChapterSlice[]
  isCompleted: boolean
  isActive: boolean
  completedSlicesCount: number
  totalSlicesCount: number
}

function parseSliceTitle(rawTitle?: string) {
  const title = (rawTitle || 'Chapter Overview').trim()
  if (title.includes(':')) {
    const parts = title.split(':')
    const prefix = parts[0]?.trim() ?? ''
    const rest = parts.slice(1).join(':').trim()
    if (prefix.length > 0 && prefix.length <= 45) {
      return {
        moduleName: prefix,
        sliceTitle: rest || prefix,
        hasExplicitPrefix: true
      }
    }
  }

  if (title.includes(' - ')) {
    const parts = title.split(' - ')
    const prefix = parts[0]?.trim() ?? ''
    const rest = parts.slice(1).join(' - ').trim()
    if (prefix.length > 0 && prefix.length <= 45) {
      return {
        moduleName: prefix,
        sliceTitle: rest || prefix,
        hasExplicitPrefix: true
      }
    }
  }

  if (title.includes('.') && !title.includes(' ')) {
    const parts = title.split('.')
    const prefix = parts[0]?.trim() ?? ''
    const rest = parts.slice(1).join('.').trim()
    if (prefix.length > 0 && prefix.length <= 35 && /^[A-Za-z0-9_]+$/.test(prefix)) {
      return {
        moduleName: prefix,
        sliceTitle: rest || prefix,
        hasExplicitPrefix: true
      }
    }
  } else if (title.includes('.')) {
    const firstSpace = title.indexOf(' ')
    const beforeSpace = title.substring(0, firstSpace)
    if (beforeSpace.includes('.')) {
      const dotIndex = beforeSpace.indexOf('.')
      const prefix = beforeSpace.substring(0, dotIndex).trim()
      const rest = (beforeSpace.substring(dotIndex + 1) + title.substring(firstSpace)).trim()
      if (prefix.length > 0 && prefix.length <= 35 && /^[A-Za-z0-9_]+$/.test(prefix)) {
        return {
          moduleName: prefix,
          sliceTitle: rest || prefix,
          hasExplicitPrefix: true
        }
      }
    }
  }

  const baseTitle = title.replace(/\s*\((?:Section|Part)\s+\d+\)/gi, '').trim()
  return {
    moduleName: baseTitle || title,
    sliceTitle: title,
    hasExplicitPrefix: false
  }
}

const chapterMilestones = computed<ChapterMilestone[]>(() => {
  if (!libraryStore.selectedBook?.chunks || !focusStore.data?.pacer) return []
  const pacer = focusStore.data.pacer
  const rawChunks = libraryStore.selectedBook.chunks
  const chunks = [...rawChunks].sort((a, b) => a.chunkOrder - b.chunkOrder)

  const list: ChapterMilestone[] = []
  let currentGroupName = ''
  let currentGroupChunks: typeof chunks = []
  let currentGroupIsStandalone = false

  const shouldClusterStandalone = chunks.length > 8
  const MAX_STANDALONE_CLUSTER_SIZE = 4

  function flushGroup() {
    if (currentGroupChunks.length === 0) return

    const slices: ChapterSlice[] = currentGroupChunks.map((c) => {
      const isCompleted = c.chunkOrder < pacer.currentChunkOrder
      const isActiveToday = c.chunkOrder === pacer.currentChunkOrder
      const isUpcoming = c.chunkOrder > pacer.currentChunkOrder
      const parsed = parseSliceTitle(c.chapterTitle)

      return {
        id: c.id,
        chunkOrder: c.chunkOrder,
        sliceTitle: parsed.sliceTitle,
        chapterTitle: c.chapterTitle,
        summaryMarkdown: c.summaryMarkdown || '',
        estimatedReadMinutes: c.estimatedReadMinutes || 5,
        isCompleted,
        isActiveToday,
        isUpcoming
      }
    })

    const isCompleted = slices.every((s) => s.isCompleted) && slices.length > 0
    const isActive = slices.some((s) => s.isActiveToday)
    const completedSlicesCount = slices.filter((s) => s.isCompleted).length
    const totalSlicesCount = slices.length

    let displayTitle = currentGroupName
    if (currentGroupIsStandalone && currentGroupChunks.length > 1) {
      const first = currentGroupChunks[0]?.chunkOrder ?? 1
      const last = currentGroupChunks[currentGroupChunks.length - 1]?.chunkOrder ?? 1
      displayTitle = `${t('roadmap.module')} ${list.length + 1}: ${currentGroupName} (${t('roadmap.slices')} ${first}–${last})`
    }

    list.push({
      chapterTitle: displayTitle,
      chapterIndex: list.length + 1,
      slices,
      isCompleted,
      isActive,
      completedSlicesCount,
      totalSlicesCount
    })

    currentGroupChunks = []
    currentGroupIsStandalone = false
  }

  for (const chunk of chunks) {
    const parsed = parseSliceTitle(chunk.chapterTitle)
    if (parsed.hasExplicitPrefix) {
      if (parsed.moduleName === currentGroupName && !currentGroupIsStandalone && currentGroupChunks.length > 0) {
        currentGroupChunks.push(chunk)
      } else {
        flushGroup()
        currentGroupName = parsed.moduleName
        currentGroupIsStandalone = false
        currentGroupChunks = [chunk]
      }
    } else {
      if (
        shouldClusterStandalone &&
        currentGroupIsStandalone &&
        currentGroupChunks.length < MAX_STANDALONE_CLUSTER_SIZE
      ) {
        currentGroupChunks.push(chunk)
      } else {
        flushGroup()
        currentGroupName = parsed.moduleName
        currentGroupIsStandalone = shouldClusterStandalone
        currentGroupChunks = [chunk]
      }
    }
  }

  flushGroup()
  return list
})

const chapterSearch = ref('')
const visibleChaptersCount = ref(30)
const expandedChapters = ref<Set<number>>(new Set())

watch(
  chapterMilestones,
  (milestones) => {
    if (expandedChapters.value.size === 0) {
      const active = milestones.find((m) => m.isActive)
      if (active) {
        expandedChapters.value.add(active.chapterIndex)
      } else if (milestones.length > 0 && milestones[0]) {
        expandedChapters.value.add(milestones[0].chapterIndex)
      }
    }
  },
  { immediate: true }
)

const filteredChapters = computed(() => {
  if (!chapterSearch.value.trim()) return chapterMilestones.value
  const query = chapterSearch.value.toLowerCase().trim()
  return chapterMilestones.value.filter(
    (c) =>
      c.chapterTitle.toLowerCase().includes(query) ||
      c.slices.some((s) => s.sliceTitle.toLowerCase().includes(query) || s.summaryMarkdown.toLowerCase().includes(query))
  )
})

const displayedChapters = computed(() => {
  return filteredChapters.value.slice(0, visibleChaptersCount.value)
})

function toggleChapter(chapterIndex: number) {
  if (expandedChapters.value.has(chapterIndex)) {
    expandedChapters.value.delete(chapterIndex)
  } else {
    expandedChapters.value.add(chapterIndex)
  }
}

function expandAll() {
  for (const c of displayedChapters.value) {
    expandedChapters.value.add(c.chapterIndex)
  }
}

function collapseAll() {
  expandedChapters.value.clear()
}

function loadMoreChapters() {
  visibleChaptersCount.value += 30
}

const estDaysRemaining = computed(() => {
  if (!focusStore.data?.pacer) return 0
  const remaining = focusStore.data.pacer.totalChunks - focusStore.data.pacer.currentChunkOrder + 1
  return Math.max(0, remaining)
})

function navigateToSlice(chunkOrder: number) {
  const bookId = selectedBookId.value || focusStore.data?.pacer?.bookId
  if (bookId) {
    router.push(`/today?bookId=${bookId}&chunkOrder=${chunkOrder}`)
  }
}

function navigateToActiveSlice() {
  const bookId = selectedBookId.value || focusStore.data?.pacer?.bookId
  const chunkOrder = focusStore.data?.pacer?.currentChunkOrder || 1
  if (bookId) {
    router.push(`/today?bookId=${bookId}&chunkOrder=${chunkOrder}`)
  }
}
</script>

<template>
  <div class="w-full px-3 sm:px-6 lg:px-8 py-5 sm:py-8 space-y-6 sm:space-y-8 animate-in fade-in duration-300">
    <BoardLayout flat class="w-full">
      <!-- ========================================================================= -->
      <!-- UNIFIED HEADER BANNER WITH SYNCHRONIZED TRACK SWITCHER                     -->
      <!-- ========================================================================= -->
      <template #header>
        <div
          :class="[
            'w-full p-4 sm:p-8 rounded-3xl bg-gradient-to-br from-indigo-50/80 via-white to-brand-50/50 dark:from-canvas-subtle dark:via-canvas dark:to-brand-950/40 border border-slate-200/90 dark:border-white/[0.08] text-slate-900 dark:text-white shadow-md dark:shadow-xl relative overflow-visible transition-all duration-300',
            isTrackMenuOpen ? 'z-40' : 'z-20'
          ]"
        >
          <!-- Isolated decorative background with overflow containment -->
          <div class="absolute inset-0 rounded-3xl overflow-hidden pointer-events-none">
            <div class="absolute -right-10 -bottom-10 w-64 h-64 bg-brand-500/10 rounded-full blur-3xl"></div>
          </div>

          <div class="relative flex flex-col md:flex-row md:items-center justify-between gap-5 sm:gap-6">
            <div class="space-y-3 max-w-2xl">
              <!-- Track Switcher Dropdown Anchor -->
              <div class="flex items-center gap-2 flex-wrap">
                <div
                  class="inline-flex items-center gap-2 px-3 py-1 rounded-full bg-brand-50 dark:bg-brand-500/20 border border-brand-200 dark:border-brand-500/30 text-brand-700 dark:text-brand-300 text-xs font-bold tracking-wide uppercase whitespace-nowrap shrink-0"
                >
                  <MapIcon class="w-3.5 h-3.5 shrink-0" :stroke-width="1.5" />
                  <span>{{ $t('roadmap.badge') }}</span>
                </div>

                <!-- Track Switcher Dropdown Menu -->
                <div ref="trackMenuRef" class="relative z-30">
                  <button
                    type="button"
                    data-testid="track-switcher-btn"
                    @click="isTrackMenuOpen = !isTrackMenuOpen"
                    class="inline-flex items-center gap-2 px-3 py-1.5 rounded-xl bg-white/90 dark:bg-canvas-elevated hover:bg-white dark:hover:bg-white/[0.06] border border-slate-200/90 dark:border-white/[0.08] text-xs sm:text-sm font-bold text-slate-800 dark:text-slate-200 transition-all shadow-sm active:scale-95 whitespace-nowrap shrink-0"
                  >
                    <BookOpen
                      class="w-4 h-4 text-brand-600 dark:text-brand-400 shrink-0"
                      :stroke-width="1.5"
                    />
                    <span class="max-w-[140px] sm:max-w-[220px] md:max-w-[280px] truncate">
                      {{ currentTrackTitle }}
                    </span>
                    <ChevronDown
                      :class="[
                        'w-3.5 h-3.5 text-slate-400 transition-transform duration-200 shrink-0',
                        isTrackMenuOpen ? 'rotate-180' : ''
                      ]"
                      :stroke-width="1.5"
                    />
                  </button>

                  <!-- Dropdown Popover Menu -->
                  <div
                    v-if="isTrackMenuOpen"
                    data-testid="track-menu-popover"
                    class="absolute left-0 top-full mt-2 w-72 sm:w-84 max-w-[calc(100vw-2rem)] max-h-[calc(100dvh-14rem)] overflow-y-auto rounded-2xl bg-white dark:bg-canvas-elevated border border-slate-200 dark:border-white/[0.08] shadow-2xl p-2 z-50 animate-in fade-in zoom-in-95 duration-150 space-y-1"
                  >
                    <!-- In-Progress Document Tracks -->
                    <div
                      v-if="availableBookTracks.length > 0"
                      class="px-3 py-1.5 text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500 whitespace-nowrap shrink-0"
                    >
                      {{ $t('roadmap.in_progress_tracks') }}
                    </div>

                    <div v-if="availableBookTracks.length > 0" class="max-h-60 overflow-y-auto space-y-1">
                      <button
                        v-for="b in availableBookTracks"
                        :key="b.id"
                        type="button"
                        :data-testid="`track-book-option-${b.id}`"
                        @click="handleSelectBookTrack(b.id)"
                        :class="[
                          'w-full text-left p-2.5 rounded-xl text-xs sm:text-sm transition-all flex flex-col gap-1.5 group',
                          selectedBookId === b.id
                            ? 'bg-brand-50/80 dark:bg-brand-950/40 border border-brand-200 dark:border-brand-800/80 text-brand-950 dark:text-brand-100 font-bold'
                            : 'hover:bg-slate-100 dark:hover:bg-white/[0.06] text-slate-700 dark:text-slate-300'
                        ]"
                      >
                        <div class="flex items-center justify-between gap-2">
                          <span class="font-bold truncate group-hover:text-brand-600 dark:group-hover:text-brand-400">
                            {{ b.title }}
                          </span>
                          <span
                            v-if="focusStore.data?.pacer?.bookId === b.id"
                            class="px-2 py-0.5 rounded-full text-xs font-bold bg-brand-600 text-white whitespace-nowrap shrink-0"
                          >
                            {{ $t('roadmap.active_badge') }}
                          </span>
                        </div>
                        <div class="flex items-center justify-between gap-2 text-xs text-slate-400 dark:text-slate-500">
                          <div class="flex-1 h-1.5 bg-slate-200 dark:bg-canvas-subtle rounded-full overflow-hidden">
                            <div
                              class="h-full bg-brand-500 rounded-full transition-all duration-300"
                              :style="{ width: `${b.progressPercentage}%` }"
                            ></div>
                          </div>
                          <span class="font-mono shrink-0 whitespace-nowrap">
                            {{ b.currentChunkOrder }}/{{ b.totalChunks }} ({{ b.progressPercentage }}%)
                          </span>
                        </div>
                      </button>
                    </div>

                    <div
                      v-else
                      class="px-3 py-3 text-center text-xs text-slate-500 dark:text-slate-400"
                    >
                      {{ $t('roadmap.no_active_books') }}
                    </div>

                    <!-- Browse Library Bridge -->
                    <div class="pt-2 border-t border-slate-100 dark:border-white/[0.08]">
                      <NuxtLink
                        to="/library"
                        data-testid="track-browse-library-link"
                        @click="isTrackMenuOpen = false"
                        class="flex items-center justify-between px-3 py-2 rounded-xl text-xs sm:text-sm font-bold text-brand-600 dark:text-brand-400 hover:bg-brand-50 dark:hover:bg-white/[0.06] transition-colors whitespace-nowrap shrink-0"
                      >
                        <span>+ {{ $t('roadmap.browse_library') }}</span>
                        <ArrowRight class="w-3.5 h-3.5 shrink-0" />
                      </NuxtLink>
                    </div>
                  </div>
                </div>
              </div>

              <!-- Header Title & Subtitle -->
              <h1 class="text-xl sm:text-3xl font-extrabold tracking-tight text-slate-900 dark:text-white">
                {{ headerTitle }}
              </h1>
              <p class="text-slate-600 dark:text-slate-300 text-sm md:text-lg leading-relaxed">
                {{ headerSubtitle }}
              </p>
            </div>

            <!-- Metric Counter Card -->
            <div
              class="flex items-center gap-3.5 sm:gap-4 bg-white/90 dark:bg-canvas-subtle/80 backdrop-blur-md p-3.5 sm:p-5 rounded-2xl border border-slate-200/80 dark:border-white/[0.08] shadow-sm shrink-0"
            >
              <div
                class="w-10 h-10 sm:w-12 sm:h-12 rounded-xl bg-brand-50 dark:bg-brand-500/20 border border-brand-200 dark:border-brand-500/30 flex items-center justify-center text-brand-600 dark:text-brand-400 shrink-0"
              >
                <Award class="w-5 h-5 sm:w-6 sm:h-6 shrink-0" />
              </div>
              <div>
                <div class="text-xs text-slate-500 dark:text-slate-400 uppercase tracking-wider font-semibold">
                  {{ $t('roadmap.progress') }}
                </div>
                <div class="text-xl sm:text-2xl font-black text-slate-900 dark:text-white flex items-baseline gap-1.5">
                  <span>{{ metricCompletedCount }}</span>
                  <span class="text-xs text-slate-500 dark:text-slate-400 font-medium whitespace-nowrap">
                    / {{ metricTotalCount }} {{ metricUnitLabel }}
                  </span>
                </div>
                <div class="text-xs text-brand-600 dark:text-brand-400 font-bold mt-0.5 flex items-center gap-2">
                  <span class="whitespace-nowrap">{{ metricProgressPercentage }}% {{ $t('roadmap.completed') }}</span>
                  <template v-if="estDaysRemaining > 0">
                    <span class="text-slate-400 dark:text-slate-500 font-normal">•</span>
                    <span class="text-slate-600 dark:text-slate-300 font-medium whitespace-nowrap">
                      {{ $t('roadmap.est_days', { days: estDaysRemaining }) }}
                    </span>
                  </template>
                </div>
              </div>
            </div>
          </div>

          <!-- Global Progress Bar -->
          <div class="mt-5 sm:mt-6 space-y-1.5">
            <div
              class="w-full h-2.5 bg-slate-200/80 dark:bg-canvas-subtle rounded-full overflow-hidden p-0.5 border border-slate-200 dark:border-white/[0.08]"
            >
              <div
                class="h-full bg-gradient-to-r from-brand-600 via-brand-500 to-brand-400 rounded-full transition-all duration-500 shadow-sm"
                :style="{ width: `${metricProgressPercentage}%` }"
              ></div>
            </div>
          </div>
        </div>
      </template>

      <!-- ========================================================================= -->
      <!-- ROADMAP VIEW SWITCHER (TIMELINE VS MINDMAP)                               -->
      <!-- ========================================================================= -->
      <template #filters>
        <div class="flex items-center justify-between gap-4 flex-wrap w-full py-1">
          <RoadmapViewSwitcher v-model="viewMode" />
        </div>
      </template>

      <!-- ========================================================================= -->
      <!-- CONTENT CONTAINER: MINDMAP OR TIMELINE                                    -->
      <!-- ========================================================================= -->
      <template #content>
        <!-- 1. MINDMAP VIEW -->
        <div v-if="viewMode === 'mindmap'" key="mindmap-view" class="w-full animate-in fade-in duration-300">
          <div
            v-if="isLoadingBookDetails"
            class="flex flex-col items-center justify-center py-20 space-y-4"
          >
            <div class="w-10 h-10 border-4 border-brand-500 border-t-transparent rounded-full animate-spin"></div>
            <p class="text-slate-500 dark:text-slate-400 text-sm font-medium">{{ $t('roadmap.loading') }}</p>
          </div>
          <div
            v-else-if="!selectedBookId && !focusStore.data?.pacer?.bookId && availableBookTracks.length === 0"
            data-testid="roadmap-empty-state-mindmap"
            class="flex flex-col items-center justify-center p-8 sm:p-12 text-center rounded-3xl bg-white dark:bg-canvas-subtle border border-slate-200/90 dark:border-white/[0.08] shadow-sm space-y-4 my-6"
          >
            <div class="w-14 h-14 sm:w-16 sm:h-16 rounded-2xl bg-brand-50 dark:bg-brand-500/20 border border-brand-200 dark:border-brand-500/30 flex items-center justify-center text-brand-600 dark:text-brand-400 shadow-sm">
              <BookOpen class="w-7 h-7 sm:w-8 sm:h-8" />
            </div>
            <div class="max-w-md space-y-1.5">
              <h3 class="text-base sm:text-lg font-bold text-slate-900 dark:text-white">
                {{ $t('roadmap.no_active_books') }}
              </h3>
              <p class="text-xs sm:text-sm text-slate-500 dark:text-slate-400 leading-relaxed">
                {{ $t('roadmap.no_active_books_desc') }}
              </p>
            </div>
            <div class="flex flex-wrap items-center justify-center gap-3 pt-2">
              <NuxtLink
                to="/library"
                class="inline-flex items-center gap-2 px-4 py-2.5 rounded-xl bg-slate-100 hover:bg-slate-200 dark:bg-white/[0.06] dark:hover:bg-white/[0.1] text-slate-800 dark:text-slate-200 font-semibold text-xs sm:text-sm transition-colors whitespace-nowrap shrink-0"
              >
                <span>{{ $t('roadmap.browse_library') }}</span>
                <ArrowRight class="w-4 h-4" />
              </NuxtLink>
              <NuxtLink
                to="/library?tab=discover"
                class="inline-flex items-center gap-2 px-4 py-2.5 rounded-xl bg-brand-600 hover:bg-brand-700 text-white font-semibold text-xs sm:text-sm shadow-sm transition-all active:scale-95 whitespace-nowrap shrink-0"
              >
                <Compass class="w-4 h-4" />
                <span>{{ $t('library.discover.browse_discover') }}</span>
              </NuxtLink>
            </div>
          </div>
          <RoadmapMindmapCanvas
            v-else
            :selected-book="libraryStore.selectedBook"
            :chapter-milestones="chapterMilestones"
            :active-book-id="selectedBookId || focusStore.data?.pacer?.bookId"
            :current-chunk-order="focusStore.data?.pacer?.currentChunkOrder"
          />
        </div>

        <!-- 2. TIMELINE VIEW -->
        <div v-else key="timeline-view" class="w-full space-y-6 sm:space-y-8 animate-in fade-in duration-300">
          <!-- Empty State when no document book is available -->
          <div
            v-if="!selectedBookId && !focusStore.data?.pacer?.bookId && availableBookTracks.length === 0 && !isLoadingBookDetails"
            data-testid="roadmap-empty-state"
            class="flex flex-col items-center justify-center p-8 sm:p-12 text-center rounded-3xl bg-white dark:bg-canvas-subtle border border-slate-200/90 dark:border-white/[0.08] shadow-sm space-y-4 my-6"
          >
            <div class="w-14 h-14 sm:w-16 sm:h-16 rounded-2xl bg-brand-50 dark:bg-brand-500/20 border border-brand-200 dark:border-brand-500/30 flex items-center justify-center text-brand-600 dark:text-brand-400 shadow-sm">
              <BookOpen class="w-7 h-7 sm:w-8 sm:h-8" />
            </div>
            <div class="max-w-md space-y-1.5">
              <h3 class="text-base sm:text-lg font-bold text-slate-900 dark:text-white">
                {{ $t('roadmap.no_active_books') }}
              </h3>
              <p class="text-xs sm:text-sm text-slate-500 dark:text-slate-400 leading-relaxed">
                {{ $t('roadmap.no_active_books_desc') }}
              </p>
            </div>
            <div class="flex flex-wrap items-center justify-center gap-3 pt-2">
              <NuxtLink
                to="/library"
                class="inline-flex items-center gap-2 px-4 py-2.5 rounded-xl bg-slate-100 hover:bg-slate-200 dark:bg-white/[0.06] dark:hover:bg-white/[0.1] text-slate-800 dark:text-slate-200 font-semibold text-xs sm:text-sm transition-colors whitespace-nowrap shrink-0"
              >
                <span>{{ $t('roadmap.browse_library') }}</span>
                <ArrowRight class="w-4 h-4" />
              </NuxtLink>
              <NuxtLink
                to="/library?tab=discover"
                class="inline-flex items-center gap-2 px-4 py-2.5 rounded-xl bg-brand-600 hover:bg-brand-700 text-white font-semibold text-xs sm:text-sm shadow-sm transition-all active:scale-95 whitespace-nowrap shrink-0"
              >
                <Compass class="w-4 h-4" />
                <span>{{ $t('library.discover.browse_discover') }}</span>
              </NuxtLink>
            </div>
          </div>

          <!-- Loading State -->
          <div v-else-if="isLoadingBookDetails" class="flex flex-col items-center justify-center py-20 space-y-4">
            <div class="w-10 h-10 border-4 border-brand-500 border-t-transparent rounded-full animate-spin"></div>
            <p class="text-slate-500 dark:text-slate-400 text-sm font-medium">{{ $t('roadmap.loading') }}</p>
          </div>

          <!-- Chapter Milestone Cards List -->
          <div v-else class="space-y-6 sm:space-y-8">
            <!-- Search & Controls Bar -->
            <div
              class="flex flex-col sm:flex-row items-stretch sm:items-center justify-between gap-3 p-2 bg-slate-100/80 dark:bg-canvas-subtle/80 rounded-2xl border border-slate-200/80 dark:border-white/[0.08]"
            >
              <div class="relative flex-1 max-w-md">
                <Search class="w-4 h-4 text-slate-400 absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
                <input
                  v-model="chapterSearch"
                  type="text"
                  :placeholder="$t('roadmap.search_chapters')"
                  class="w-full pl-10 pr-4 py-2 bg-white dark:bg-canvas-elevated border border-slate-200/80 dark:border-white/[0.08] rounded-xl text-xs sm:text-sm text-slate-900 dark:text-slate-100 placeholder-slate-400 focus:border-brand-500 focus:outline-none transition-colors"
                />
              </div>
              <div class="flex items-center gap-2 self-end sm:self-auto">
                <button
                  @click="expandAll"
                  type="button"
                  class="px-3 py-1.5 rounded-lg border border-slate-200/80 dark:border-white/[0.08] hover:bg-slate-100 dark:hover:bg-white/[0.04] text-xs font-semibold text-slate-600 dark:text-slate-400 transition-colors whitespace-nowrap shrink-0"
                >
                  {{ $t('roadmap.expand_all') }}
                </button>
                <button
                  @click="collapseAll"
                  type="button"
                  class="px-3 py-1.5 rounded-lg border border-slate-200/80 dark:border-white/[0.08] hover:bg-slate-100 dark:hover:bg-white/[0.04] text-xs font-semibold text-slate-600 dark:text-slate-400 transition-colors whitespace-nowrap shrink-0"
                >
                  {{ $t('roadmap.collapse_all') }}
                </button>
              </div>
            </div>

            <!-- Continuous Vertical Spine Container -->
            <div class="relative pl-6 sm:pl-10 space-y-6 sm:space-y-8">
              <!-- Timeline Spine Line -->
              <div class="absolute left-2.5 sm:left-4.5 top-5 bottom-5 w-0.5 bg-gradient-to-b from-brand-500/50 via-brand-500/20 to-slate-200/60 dark:to-white/[0.08] pointer-events-none"></div>

              <section
                v-for="chapter in displayedChapters"
                :key="chapter.chapterTitle"
                class="relative space-y-4 sm:space-y-5"
              >
                <!-- Timeline Milestone Node Bead on Spine -->
                <div
                  :class="[
                    'absolute -left-6 sm:-left-10 top-5 -translate-x-1/2 w-5 h-5 sm:w-6 sm:h-6 rounded-full flex items-center justify-center text-xs font-bold transition-all z-10 select-none',
                    chapter.isCompleted
                      ? 'bg-brand-600 text-white ring-4 ring-slate-50 dark:ring-canvas shadow-sm'
                      : chapter.isActive
                        ? 'bg-brand-600 text-white ring-4 ring-slate-50 dark:ring-canvas shadow-md shadow-brand-500/40 animate-pulse'
                        : 'bg-slate-200 dark:bg-canvas-elevated text-slate-500 dark:text-slate-400 border border-slate-300 dark:border-white/[0.12] ring-4 ring-slate-50 dark:ring-canvas'
                  ]"
                >
                  <CheckCircle2 v-if="chapter.isCompleted" class="w-3 h-3" />
                  <Clock v-else-if="chapter.isActive" class="w-3 h-3 text-amber-300" />
                  <span v-else>{{ chapter.chapterIndex }}</span>
                </div>

                <!-- Chapter Milestone Header Card (Clickable Accordion) -->
                <div
                  @click="toggleChapter(chapter.chapterIndex)"
                  class="flex flex-col sm:flex-row sm:items-center justify-between p-4 sm:p-5 rounded-2xl bg-white dark:bg-canvas-subtle border border-slate-200/90 dark:border-white/[0.08] shadow-sm gap-3 sm:gap-4 cursor-pointer hover:border-brand-500/50 dark:hover:border-white/[0.16] transition-all select-none"
                >
                  <div class="flex items-center gap-3 sm:gap-3.5">
                    <div
                      :class="[
                        'w-9 h-9 sm:w-10 sm:h-10 rounded-xl flex items-center justify-center font-bold text-sm shrink-0 transition-colors',
                        chapter.isCompleted
                          ? 'bg-brand-50 dark:bg-brand-950/60 border border-brand-200 dark:border-brand-800 text-brand-600 dark:text-brand-400'
                          : chapter.isActive
                            ? 'bg-amber-50 dark:bg-amber-950/60 border border-amber-200 dark:border-amber-800 text-amber-600 dark:text-amber-400'
                            : 'bg-slate-100 dark:bg-canvas-elevated border border-slate-200 dark:border-white/[0.08] text-slate-600 dark:text-slate-300'
                      ]"
                    >
                      <span>{{ chapter.chapterIndex }}</span>
                    </div>

                    <div>
                      <div class="flex items-center gap-2 flex-wrap">
                        <h2 class="text-sm sm:text-lg font-bold text-slate-900 dark:text-slate-100">
                          {{ chapter.chapterTitle }}
                        </h2>
                        <span
                          v-if="chapter.isActive"
                          class="text-xs px-2.5 py-0.5 rounded-full bg-amber-100 dark:bg-amber-950/60 border border-amber-300 dark:border-amber-800 text-amber-800 dark:text-amber-300 font-bold flex items-center gap-1 whitespace-nowrap shrink-0"
                        >
                          <Clock class="w-3 h-3 text-amber-500 shrink-0" />
                          <span>{{ $t('roadmap.today') }}</span>
                        </span>
                      </div>
                      <p class="text-xs sm:text-sm text-slate-500 dark:text-slate-400 mt-0.5">
                        {{ chapter.completedSlicesCount }}/{{ chapter.totalSlicesCount }} {{ $t('roadmap.slices') }}
                        {{ $t('roadmap.completed') }}
                      </p>
                    </div>
                  </div>

                  <!-- Chapter Progress & Jump Action -->
                  <div class="flex items-center gap-3 shrink-0 self-end sm:self-auto" @click.stop>
                    <div class="w-20 sm:w-28 h-2 bg-slate-100 dark:bg-canvas-elevated rounded-full overflow-hidden">
                      <div
                        class="h-full bg-brand-500 rounded-full transition-all duration-300"
                        :style="{ width: `${(chapter.completedSlicesCount / chapter.totalSlicesCount) * 100}%` }"
                      ></div>
                    </div>

                    <button
                      v-if="chapter.isActive"
                      @click="navigateToActiveSlice"
                      class="px-3 py-1.5 rounded-xl bg-amber-500 hover:bg-amber-400 text-slate-950 text-xs font-bold transition-all shadow-sm active:scale-95 whitespace-nowrap shrink-0"
                    >
                      {{ $t('roadmap.start_today') }}
                    </button>

                    <button
                      @click="toggleChapter(chapter.chapterIndex)"
                      type="button"
                      class="p-1 rounded-lg text-slate-400 hover:text-slate-600 dark:hover:text-slate-200"
                    >
                      <component
                        :is="expandedChapters.has(chapter.chapterIndex) ? ChevronDown : ChevronRight"
                        class="w-5 h-5 transition-transform"
                      />
                    </button>
                  </div>
                </div>

                <!-- Slices Grid (Collapsible) -->
                <div
                  v-show="expandedChapters.has(chapter.chapterIndex)"
                  class="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4 animate-in fade-in duration-200"
                >
                  <div
                    v-for="slice in chapter.slices"
                    :key="slice.id"
                    @click="navigateToSlice(slice.chunkOrder)"
                    :class="[
                      'p-5 rounded-2xl border transition-all duration-200 cursor-pointer h-full flex flex-col justify-between group relative overflow-hidden select-none',
                      slice.isActiveToday
                        ? 'bg-brand-500/10 dark:bg-brand-500/15 border-brand-500 dark:border-brand-400 shadow-lg shadow-brand-500/10 ring-2 ring-brand-500/30'
                        : slice.isCompleted
                          ? 'bg-white dark:bg-canvas-subtle border-brand-500/40 dark:border-brand-500/40 hover:border-brand-500 hover:shadow-sm'
                          : 'bg-slate-50/70 dark:bg-canvas-elevated/40 border-slate-200/80 dark:border-white/[0.06] hover:border-brand-500/40 hover:shadow-sm'
                    ]"
                  >
                    <!-- Top Slice Indicator & Badges -->
                    <div class="flex items-start justify-between gap-2 mb-3">
                      <div class="flex items-center gap-2">
                        <span
                          :class="[
                            'w-7 h-7 rounded-lg text-xs font-black flex items-center justify-center shrink-0 transition-colors',
                            slice.isActiveToday
                              ? 'bg-amber-500 text-white shadow-sm'
                              : slice.isCompleted
                                ? 'bg-brand-600 text-white'
                                : 'bg-slate-200 dark:bg-canvas-elevated text-slate-700 dark:text-slate-300'
                          ]"
                        >
                          #{{ slice.chunkOrder }}
                        </span>

                        <span
                          class="text-xs px-2 py-0.5 rounded-md font-bold uppercase tracking-wider border bg-brand-50 dark:bg-brand-950/40 text-brand-700 dark:text-brand-300 border-brand-200 dark:border-brand-800 whitespace-nowrap shrink-0"
                        >
                          {{ $t('roadmap.slice') }} {{ slice.chunkOrder }}
                        </span>
                      </div>

                      <!-- Status Icon Badge -->
                      <div>
                        <span
                          v-if="slice.isActiveToday"
                          class="flex items-center gap-1 text-xs font-bold text-amber-600 dark:text-amber-400 bg-amber-100 dark:bg-amber-950/60 px-2.5 py-0.5 rounded-full border border-amber-300 dark:border-amber-700 animate-pulse whitespace-nowrap shrink-0"
                        >
                          <Clock class="w-3.5 h-3.5 text-amber-500 shrink-0" />
                          <span>{{ $t('roadmap.today') }}</span>
                        </span>
                        <span
                          v-else-if="slice.isCompleted"
                          class="flex items-center gap-1 text-xs font-bold text-brand-600 dark:text-brand-400 bg-brand-50 dark:bg-brand-950/60 px-2.5 py-0.5 rounded-full border border-brand-200 dark:border-brand-800 whitespace-nowrap shrink-0"
                        >
                          <CheckCircle2 class="w-3.5 h-3.5 text-brand-500 shrink-0" />
                          <span>Pass</span>
                        </span>
                        <span
                          v-else
                          class="text-xs font-semibold text-slate-500 dark:text-slate-400 bg-slate-100 dark:bg-canvas-elevated border border-transparent dark:border-white/[0.06] px-2.5 py-0.5 rounded-full whitespace-nowrap shrink-0"
                        >
                          <Eye class="w-3.5 h-3.5 inline mr-0.5 shrink-0" />
                          <span>{{ $t('roadmap.ready') }}</span>
                        </span>
                      </div>
                    </div>

                    <!-- Summary Preview -->
                    <div class="space-y-1.5 mb-4 flex-1">
                      <h4
                        v-if="slice.sliceTitle"
                        class="text-sm sm:text-base font-bold text-slate-900 dark:text-slate-100 line-clamp-1 group-hover:text-brand-600 dark:group-hover:text-brand-400 transition-colors"
                      >
                        {{ slice.sliceTitle }}
                      </h4>
                      <div class="min-h-[4.25rem]">
                        <p class="text-sm text-slate-600 dark:text-slate-400 line-clamp-3 leading-relaxed">
                          {{ slice.summaryMarkdown }}
                        </p>
                      </div>
                    </div>

                    <!-- Action Link -->
                    <div
                      class="pt-2.5 border-t border-slate-100 dark:border-white/[0.08] flex items-center justify-between text-xs sm:text-sm font-semibold"
                    >
                      <span
                        :class="[
                          slice.isActiveToday
                            ? 'text-amber-600 dark:text-amber-400 font-bold'
                            : slice.isCompleted
                              ? 'text-brand-600 dark:text-brand-400'
                              : 'text-slate-500 dark:text-slate-400 group-hover:text-brand-600 dark:group-hover:text-brand-400'
                        ]"
                      >
                        {{
                          slice.isActiveToday
                            ? $t('roadmap.start_today')
                            : slice.isCompleted
                              ? $t('roadmap.review_day')
                              : $t('roadmap.view_lesson')
                        }}
                      </span>
                      <ArrowRight
                        class="w-3.5 h-3.5 text-slate-400 group-hover:text-brand-500 group-hover:translate-x-0.5 transition-transform shrink-0"
                      />
                    </div>
                  </div>
                </div>
              </section>
            </div>

            <!-- Load More Chapters Button -->
            <div v-if="filteredChapters.length > visibleChaptersCount" class="flex justify-center pt-4 pb-6">
              <button
                @click="loadMoreChapters"
                type="button"
                class="flex items-center gap-2 px-6 py-3 rounded-2xl bg-brand-600 hover:bg-brand-500 text-white text-xs sm:text-sm font-bold shadow-md shadow-brand-500/20 transition-all active:scale-95 whitespace-nowrap shrink-0"
              >
                <span>{{
                  $t('roadmap.load_more_chapters', {
                    count: Math.min(30, filteredChapters.length - visibleChaptersCount),
                    remaining: filteredChapters.length - visibleChaptersCount
                  })
                }}</span>
                <ChevronDown class="w-4 h-4 shrink-0" />
              </button>
            </div>
          </div>
        </div>
      </template>
    </BoardLayout>
  </div>
</template>

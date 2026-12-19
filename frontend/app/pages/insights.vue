<script setup lang="ts">
import { ref, onMounted, computed } from 'vue'
import { useEventListener } from '@vueuse/core'
import {
  Sparkles,
  Shuffle,
  ChevronLeft,
  ChevronRight,
  Bookmark,
  BookmarkCheck,
  Zap,
  CheckCircle2,
  XCircle,
  Cpu,
  Compass,
  ExternalLink,
  Plus,
  X,
  Lightbulb,
  FileCode2
} from 'lucide-vue-next'
import { useInsightsStore } from '~/stores/useInsightsStore'
import { useAuthStore } from '~/stores/useAuthStore'
import { useApiError } from '~/composables/useApiError'
import { useCategoryStore, type CategoryDescriptor } from '~/stores/useCategoryStore'
import AppSelect from '~/components/common/AppSelect.vue'
import MarkdownIt from 'markdown-it'

const { t, locale } = useI18n()
const { formatError } = useApiError()
const authStore = useAuthStore()
const insightsStore = useInsightsStore()
const categoryStore = useCategoryStore()
const toast = useToast()
const md = new MarkdownIt({ html: false, linkify: true, typographer: true })

const viewMode = ref<'explore' | 'saved'>('explore')
const bookmarkedCount = computed(() => insightsStore.bookmarkedInsights.length)

function renderMarkdown(raw: string | undefined | null): string {
  if (!raw) return ''
  const clean = raw.normalize('NFC').replace(/\\n/g, '\n').replace(/\\`/g, '`')
  return md.render(clean)
}

const renderedSummaryHtml = computed(() => {
  return renderMarkdown(insightsStore.currentInsight?.summaryMarkdown)
})

const renderedUnderTheHoodHtml = computed(() => {
  return renderMarkdown(insightsStore.currentInsight?.underTheHoodMarkdown)
})

const parsedBenchmarkStats = computed<string[]>(() => {
  const raw = insightsStore.currentInsight?.benchmarkStats
  if (!raw) return []
  return raw
    .split('|')
    .map(item => item.replace(/^[\p{Extended_Pictographic}\p{Emoji}\s]+/u, '').trim())
    .filter(item => item.length > 0)
})

const isGenerateModalOpen = ref(false)
const customTopicInput = ref('')
const activeCodeTab = ref<'solution' | 'problem'>('solution')

const generationCategoryId = ref('')
const generationCategory = computed(() => categoryStore.getCategoryById(generationCategoryId.value))
const currentSuggestedTopics = computed(() => insightsStore.suggestedTopics[generationCategoryId.value] ?? [])
const canGenerate = computed(() => !insightsStore.isGenerating && !categoryStore.error && !!generationCategory.value?.isActive && !!customTopicInput.value.trim())
const categoryMessage = computed(() => categoryStore.error || !categoryStore.hasLoaded
  ? t('categories.metadataUnavailable')
  : !categoryStore.activeCategories.length
    ? t('categories.noActiveCategories')
    : t('categories.selectCategory'))

function pickRandomTopic() {
  const topics = currentSuggestedTopics.value
  const choice = topics[Math.floor(Math.random() * topics.length)]
  if (choice) customTopicInput.value = choice
}

function categoryLabel(category: CategoryDescriptor) {
  const current = categoryStore.getCategoryById(category.id) ?? category
  return `${categoryStore.getCategoryName(current, locale.value)}${current.isActive ? '' : ` · ${t('categories.inactive')}`}`
}

const computedCategories = computed(() => [
  { id: null as string | null, label: t('insights.all_categories') },
  ...categoryStore.allCategories.map(category => ({ id: category.id, label: categoryLabel(category) }))
])
const generationCategoryOptions = computed(() => categoryStore.activeCategories
  .map(category => ({ value: category.id, label: categoryLabel(category) })))
const modalPlaceholder = computed(() => t('insights.generate_topic_placeholder'))
const modalDescription = computed(() => t('insights.generate_modal_desc'))

onMounted(async () => {
  if (!authStore.isLoggedIn) {
    return navigateTo({
      path: '/login',
      query: { redirect: '/insights' }
    })
  }
  await Promise.all([
    categoryStore.ensureCategories(),
    insightsStore.fetchFeed(),
    insightsStore.fetchMetadata(),
    insightsStore.fetchBookmarkedInsights()
  ])
})

function handleKeyDown(e: KeyboardEvent) {
  // Prevent keydown during text input in modal
  if (isGenerateModalOpen.value || ['INPUT', 'TEXTAREA'].includes((e.target as HTMLElement)?.tagName)) {
    return
  }

  if (e.code === 'Space' || e.key === 'ArrowRight') {
    e.preventDefault()
    if (insightsStore.hasNext) {
      insightsStore.nextInsight()
    }
  } else if (e.key === 'ArrowLeft') {
    e.preventDefault()
    if (insightsStore.hasPrev) {
      insightsStore.prevInsight()
    }
  }
}

useEventListener(typeof window !== 'undefined' ? window : null, 'keydown', handleKeyDown)

async function switchViewMode(mode: 'explore' | 'saved') {
  if (mode === 'saved') {
    if (!authStore.isAuthenticated) {
      toast.warning(t('insights.toast_login_required_saved'))
      return
    }
    viewMode.value = 'saved'
    await insightsStore.fetchFeed(insightsStore.selectedCategoryId, null, true)
  } else {
    viewMode.value = 'explore'
    await insightsStore.fetchFeed(insightsStore.selectedCategoryId, null, false)
  }
}

async function handleCategorySelect(catId: string | null) {
  const onlySaved = viewMode.value === 'saved'
  await insightsStore.fetchFeed(catId, null, onlySaved)
}

async function handleToggleBookmark(id: string) {
  try {
    const res = await insightsStore.toggleBookmark(id)
    if (res?.isBookmarked) {
      toast.success(t('insights.toast_bookmark_added'))
    } else {
      toast.info(t('insights.toast_bookmark_removed'))
    }
  } catch (err: unknown) {
    const apiErr = err as { message?: string; status?: number; response?: { status?: number } }
    if (apiErr?.message === 'UNAUTHENTICATED' || apiErr?.response?.status === 401 || apiErr?.status === 401) {
      toast.warning(t('insights.toast_login_required_bookmark'))
    } else {
      toast.error(formatError(err, 'insights.toast_bookmark_failed'))
    }
  }
}


async function handleGenerateSubmit() {
  if (!canGenerate.value) return
  try {
    await insightsStore.generateWithAi(generationCategoryId.value, customTopicInput.value.trim(), locale.value)
    toast.success(t('insights.toast_generate_success'))
    isGenerateModalOpen.value = false
    customTopicInput.value = ''
  } catch (err: unknown) {
    toast.error(formatError(err, 'insights.toast_generate_failed'))
  }
}

function getCategoryBadge(category: CategoryDescriptor) {
  return {
    text: categoryLabel(category),
    color: 'bg-brand-50 dark:bg-brand-950/50 text-brand-700 dark:text-brand-300 border-brand-200 dark:border-brand-800'
  }
}
</script>

<template>
  <div class="py-4 sm:py-6 px-4 sm:px-6 lg:px-8 bg-slate-50 dark:bg-canvas min-h-[calc(100vh-3.5rem)] sm:min-h-[calc(100vh-3.75rem)] transition-colors duration-200">
    <div class="max-w-7xl mx-auto space-y-4">
      <!-- 1. Header Banner -->
      <div class="p-5 sm:p-6 rounded-2xl glass-panel border border-slate-200/80 dark:border-white/[0.08] text-slate-900 dark:text-white shadow-sm relative overflow-hidden transition-all">
        <div class="flex flex-col sm:flex-row sm:items-center justify-between gap-3 sm:gap-4 relative z-10">
            <div class="space-y-1 flex-1 min-w-0">
              <h1 class="text-xl sm:text-2xl font-black text-slate-900 dark:text-white tracking-tight leading-tight">
                {{ $t('insights.title') }}
              </h1>

              <p class="text-slate-500 dark:text-slate-400 text-xs sm:text-sm font-medium leading-relaxed max-w-2xl">
                {{ $t('insights.subtitle') }}
              </p>
            </div>

            <div class="flex items-center gap-2 sm:gap-2.5 shrink-0 flex-wrap sm:flex-nowrap w-full sm:w-auto">
              <button
                @click="insightsStore.shuffle()"
                class="flex-1 sm:flex-initial flex items-center justify-center gap-1.5 px-3.5 sm:px-4 py-2 rounded-xl bg-white dark:bg-canvas-subtle hover:bg-slate-50 dark:hover:bg-canvas-elevated text-slate-700 dark:text-slate-200 text-xs sm:text-sm font-bold transition-all border border-slate-200/80 dark:border-white/[0.08] shadow-sm active:scale-95 whitespace-nowrap shrink-0 cursor-pointer"
                :title="$t('insights.shuffle')"
              >
                <Shuffle class="w-4 h-4 text-slate-500 dark:text-slate-400" />
                <span>{{ $t('insights.shuffle') }}</span>
              </button>

              <button
                @click="isGenerateModalOpen = true"
                class="flex-1 sm:flex-initial flex items-center justify-center gap-1.5 px-3.5 sm:px-4 py-2 rounded-xl bg-brand-600 hover:bg-brand-500 text-white text-xs sm:text-sm font-bold transition-all shadow-md shadow-brand-500/20 active:scale-95 whitespace-nowrap shrink-0 cursor-pointer"
              >
                <Plus class="w-4 h-4" />
                <span>{{ $t('insights.generate_ai') }}</span>
              </button>
            </div>
        </div>
      </div>

      <!-- 2. Controls & Filter Bar -->
      <div class="flex flex-col sm:flex-row items-stretch sm:items-center justify-between gap-3 w-full pt-1">
            <!-- View Mode Switcher -->
            <div class="flex items-center gap-1.5 p-1 bg-slate-100 dark:bg-canvas-subtle border border-slate-200/80 dark:border-white/[0.08] rounded-xl w-fit shrink-0">
              <button
                @click="switchViewMode('explore')"
                :class="[
                  'px-3.5 py-1.5 rounded-lg text-xs font-bold transition-colors inline-flex items-center gap-1.5 whitespace-nowrap shrink-0 border cursor-pointer',
                  viewMode === 'explore'
                    ? 'bg-white dark:bg-canvas-elevated text-brand-600 dark:text-brand-400 border-slate-200/80 dark:border-white/[0.12] shadow-sm'
                    : 'border-transparent text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-slate-200'
                ]"
              >
                <Compass class="w-3.5 h-3.5 text-brand-500" />
                <span>{{ $t('insights.view_explore') }}</span>
              </button>
              <button
                @click="switchViewMode('saved')"
                :class="[
                  'px-3.5 py-1.5 rounded-lg text-xs font-bold transition-colors inline-flex items-center gap-1.5 whitespace-nowrap shrink-0 border cursor-pointer',
                  viewMode === 'saved'
                    ? 'bg-white dark:bg-canvas-elevated text-brand-600 dark:text-brand-400 border-slate-200/80 dark:border-white/[0.12] shadow-sm'
                    : 'border-transparent text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-slate-200'
                ]"
              >
                <BookmarkCheck class="w-3.5 h-3.5 text-brand-500" />
                <span>{{ $t('insights.view_saved', { count: bookmarkedCount }) }}</span>
              </button>
            </div>

            <!-- Category Filter Bar -->
            <div class="flex items-center gap-1.5 overflow-x-auto pb-0.5 sm:pb-0">
              <button
                v-for="cat in computedCategories"
                :key="String(cat.id)"
                @click="handleCategorySelect(cat.id)"
                :aria-pressed="insightsStore.selectedCategoryId === cat.id"
                :class="[
                  'px-3 py-1.5 rounded-xl text-xs font-semibold transition-colors duration-150 shrink-0 border whitespace-nowrap cursor-pointer',
                  insightsStore.selectedCategoryId === cat.id
                    ? 'bg-brand-600 text-white border-transparent shadow-sm shadow-brand-500/20'
                    : 'bg-white dark:bg-canvas-subtle text-slate-600 dark:text-slate-400 border-slate-200/80 dark:border-white/[0.08] hover:bg-slate-50 dark:hover:bg-canvas-elevated hover:border-slate-300 dark:hover:border-white/[0.16]'
                ]"
              >
                {{ cat.label }}
              </button>
            </div>
      </div>
      <div v-if="categoryStore.error" role="status" class="text-sm text-slate-600 dark:text-slate-300">
        {{ $t('categories.metadataUnavailable') }}
        <button type="button" class="underline font-semibold" @click="categoryStore.fetchCategories(true)">{{ $t('categories.retry') }}</button>
      </div>

      <!-- 3. Content Surface: Loading, Empty, or Active Insight Card -->
          <!-- Main Card Container Loading -->
          <div v-if="insightsStore.isLoading" class="flex flex-col items-center justify-center py-20 space-y-4">
            <div class="w-10 h-10 border-4 border-brand-500/20 border-t-brand-500 rounded-full animate-spin"></div>
            <p class="text-sm font-semibold text-slate-500 dark:text-slate-400">{{ $t('insights.loading') }}</p>
          </div>

          <!-- Empty State: Saved Mode -->
          <div
            v-else-if="!insightsStore.currentInsight && viewMode === 'saved'"
            class="p-8 sm:p-12 text-center rounded-2xl sm:rounded-3xl glass-card border border-slate-200/80 dark:border-white/[0.08] space-y-4"
          >
            <div class="w-12 h-12 rounded-2xl bg-brand-500/10 flex items-center justify-center mx-auto text-brand-500 border border-brand-500/20">
              <BookmarkCheck class="w-6 h-6" />
            </div>
            <h3 class="text-lg font-bold text-slate-900 dark:text-white">{{ $t('insights.saved_empty_title') }}</h3>
            <p class="text-sm text-slate-500 dark:text-slate-400 max-w-md mx-auto">{{ $t('insights.saved_empty_desc') }}</p>
            <button
              @click="switchViewMode('explore')"
              class="px-5 py-2.5 rounded-xl bg-brand-600 text-white text-sm font-bold hover:bg-brand-500 shadow-md shadow-brand-500/20 transition-all inline-flex items-center gap-2 whitespace-nowrap shrink-0"
            >
              <Compass class="w-4 h-4" />
              <span>{{ $t('insights.saved_empty_cta') }}</span>
            </button>
          </div>

          <!-- Empty State: Explore Mode -->
          <div
            v-else-if="!insightsStore.currentInsight"
            class="p-8 sm:p-12 text-center rounded-2xl sm:rounded-3xl glass-card border border-slate-200/80 dark:border-white/[0.08] space-y-4"
          >
            <div class="w-12 h-12 rounded-2xl bg-brand-500/10 flex items-center justify-center mx-auto text-brand-500 border border-brand-500/20">
              <Lightbulb class="w-6 h-6" />
            </div>
            <h3 class="text-lg font-bold text-slate-900 dark:text-white">{{ $t('insights.empty_title') }}</h3>
            <p class="text-sm text-slate-500 dark:text-slate-400 max-w-md mx-auto">{{ $t('insights.empty_desc') }}</p>
            <button
              @click="isGenerateModalOpen = true"
              class="px-5 py-2.5 rounded-xl bg-brand-600 text-white text-sm font-bold hover:bg-brand-500 shadow-md shadow-brand-500/20 transition-all whitespace-nowrap shrink-0"
            >
              {{ $t('insights.generate_ai') }}
            </button>
          </div>

          <!-- Active Insight Card -->
          <div
            v-else
            class="rounded-2xl sm:rounded-3xl glass-card border border-slate-200/80 dark:border-white/[0.08] shadow-xl overflow-hidden transition-all duration-300"
          >
      <!-- Card Top Header -->
      <div class="p-4 sm:p-7 md:p-8 border-b border-slate-100 dark:border-white/[0.06] space-y-3.5 sm:space-y-4">
        <div class="flex items-center justify-between gap-3">
          <div class="flex flex-wrap items-center gap-1.5 sm:gap-2 min-w-0">
            <span :class="['px-2.5 sm:px-3 py-1 rounded-full text-xs sm:text-sm font-bold border shrink-0', getCategoryBadge(insightsStore.currentInsight.category).color]">
              {{ getCategoryBadge(insightsStore.currentInsight.category).text }}
            </span>

            <span
              v-for="tag in insightsStore.currentInsight.tags"
              :key="tag"
              class="px-2 py-0.5 rounded-md bg-slate-100 dark:bg-canvas-subtle text-slate-600 dark:text-slate-400 border border-slate-200/60 dark:border-white/[0.06] text-xs font-mono font-medium"
            >
              #{{ String(tag).trim().replace(/^#+/, '') }}
            </span>
          </div>

          <div class="flex items-center gap-2 shrink-0">
            <!-- Bookmark Button -->
            <button
              @click="handleToggleBookmark(insightsStore.currentInsight.id)"
              :class="[
                'p-1.5 sm:p-2 rounded-xl transition-all shrink-0 flex items-center gap-1.5 border active:scale-95',
                insightsStore.currentInsight.isBookmarkedByUser
                  ? 'bg-brand-500/10 text-brand-400 border-brand-500/20 shadow-sm'
                  : 'bg-white dark:bg-canvas-subtle text-slate-400 hover:text-brand-400 hover:bg-slate-100 dark:hover:bg-canvas-elevated border-slate-200/80 dark:border-white/[0.08]'
              ]"
              :title="insightsStore.currentInsight.isBookmarkedByUser ? $t('insights.saved') : $t('insights.save_bookmark')"
            >
              <BookmarkCheck v-if="insightsStore.currentInsight.isBookmarkedByUser" class="w-4 h-4 text-brand-400 fill-brand-400/20" />
              <Bookmark v-else class="w-4 h-4" />
              <span class="text-xs font-bold font-mono">{{ insightsStore.currentInsight.bookmarksCount }}</span>
            </button>
          </div>
        </div>

        <h2 class="text-lg sm:text-2xl font-black text-slate-900 dark:text-white tracking-tight leading-snug">
          {{ insightsStore.currentInsight.title }}
        </h2>

        <!-- Benchmark Telemetry Chips Row -->
        <div v-if="parsedBenchmarkStats.length" class="flex flex-wrap items-center gap-2 pt-0.5">
          <div
            v-for="(stat, idx) in parsedBenchmarkStats"
            :key="idx"
            class="inline-flex items-center gap-1.5 px-3 py-1 rounded-xl bg-brand-50/80 dark:bg-brand-950/40 border border-brand-200/80 dark:border-brand-500/20 text-brand-700 dark:text-brand-300 text-xs sm:text-sm font-semibold shadow-sm"
          >
            <Zap class="w-3.5 h-3.5 fill-brand-500 text-brand-500 shrink-0" />
            <span>{{ stat }}</span>
          </div>
        </div>
        <!-- eslint-disable-next-line vue/no-v-html -- Markdown-it disables raw HTML, escapes attributes, and validates link URLs. -->
        <div v-html="renderedSummaryHtml"
          class="prose dark:prose-invert max-w-none text-sm md:text-lg text-slate-700 dark:text-slate-200 leading-relaxed font-normal"
        ></div>
      </div>

      <!-- Code Snippets Showcase (Unified Developer Terminal Header) -->
      <div class="p-4 sm:p-7 md:p-8 bg-slate-50/60 dark:bg-canvas-subtle/50 border-b border-slate-100 dark:border-white/[0.06]">
        <div class="max-w-full">
          <CommonShikiCodeBlock
            :code="activeCodeTab === 'solution' ? (insightsStore.currentInsight.solutionSnippet || '') : (insightsStore.currentInsight.problemSnippet || '')"
            :tags="insightsStore.currentInsight.tags"
          >
            <template #left>
              <div class="flex items-center gap-2.5">
                <FileCode2 class="h-4 w-4 shrink-0 text-brand-500 dark:text-brand-400" />
                <div class="flex items-center p-0.5 rounded-lg bg-slate-200/80 dark:bg-black/40 border border-slate-300/80 dark:border-white/[0.06]">
                  <button
                    type="button"
                    @click="activeCodeTab = 'solution'"
                    :class="[
                      'inline-flex items-center gap-1.5 px-3 py-1 rounded-md text-xs font-bold transition-colors duration-150 cursor-pointer',
                      activeCodeTab === 'solution'
                        ? 'bg-brand-500/20 text-brand-700 dark:text-brand-300 border border-brand-500/30 shadow-xs'
                        : 'text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-slate-200 border border-transparent'
                    ]"
                  >
                    <CheckCircle2 class="w-3.5 h-3.5 text-brand-500 dark:text-brand-400" />
                    <span>{{ $t('insights.solution_tab') }}</span>
                  </button>
                  <button
                    type="button"
                    @click="activeCodeTab = 'problem'"
                    :class="[
                      'inline-flex items-center gap-1.5 px-3 py-1 rounded-md text-xs font-bold transition-colors duration-150 cursor-pointer',
                      activeCodeTab === 'problem'
                        ? 'bg-rose-500/20 text-rose-700 dark:text-rose-300 border border-rose-500/30 shadow-xs'
                        : 'text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-slate-200 border border-transparent'
                    ]"
                  >
                    <XCircle class="w-3.5 h-3.5 text-rose-500 dark:text-rose-400" />
                    <span>{{ $t('insights.problem_tab') }}</span>
                  </button>
                </div>
              </div>
            </template>
          </CommonShikiCodeBlock>
        </div>
      </div>

      <!-- Under The Hood Deep Dive -->
      <div class="p-4 sm:p-8 space-y-3.5 sm:space-y-4">
        <div class="flex items-center gap-2 text-slate-900 dark:text-white font-bold text-sm sm:text-base">
          <Cpu class="w-5 h-5 text-brand-600 dark:text-brand-400" />
          <span>{{ $t('insights.underthehood_title') }}</span>
        </div>

        <!-- eslint-disable-next-line vue/no-v-html -- Markdown-it disables raw HTML, escapes attributes, and validates link URLs. -->
        <div v-html="renderedUnderTheHoodHtml"
          class="prose dark:prose-invert max-w-none text-sm md:text-lg text-slate-700 dark:text-slate-300 leading-relaxed"
        ></div>

        <div v-if="insightsStore.currentInsight.sourceUrl" class="pt-3 border-t border-slate-100 dark:border-slate-800 flex flex-col sm:flex-row items-start sm:items-center justify-between gap-1 text-xs sm:text-sm text-slate-400">
          <span>Official Documentation & Architecture Benchmark:</span>
          <a
            :href="insightsStore.currentInsight.sourceUrl"
            target="_blank"
            rel="noopener noreferrer"
            class="inline-flex items-center gap-1 text-brand-600 dark:text-brand-400 hover:underline font-semibold"
          >
            <span>Learn More</span>
            <ExternalLink class="w-3.5 h-3.5" />
          </a>
        </div>
      </div>

      <!-- Navigation & Action Footer -->
      <div class="p-4 sm:p-6 bg-slate-50 dark:bg-canvas-subtle/70 border-t border-slate-200/80 dark:border-white/[0.06] flex flex-col sm:flex-row items-center justify-between gap-3 sm:gap-4">
        <!-- Counter and Keyboard Hint -->
        <div class="flex items-center gap-3 text-xs sm:text-sm font-semibold text-slate-500 dark:text-slate-400">
          <span>
            {{ $t('insights.card_counter', { current: insightsStore.currentIndex + 1, total: insightsStore.insights.length }) }}
          </span>
          <span class="hidden sm:inline-block w-1 h-1 rounded-full bg-slate-300 dark:bg-slate-700"></span>
          <span class="hidden sm:inline-flex items-center gap-1 px-2 py-0.5 rounded-md bg-slate-200 dark:bg-slate-800 text-xs font-mono text-slate-600 dark:text-slate-300">
            {{ $t('insights.keyboard_hint') }}
          </span>
        </div>

        <!-- Prev / Next Controls -->
        <div class="flex items-center gap-2 sm:gap-3 w-full sm:w-auto justify-between sm:justify-end">
          <button
            @click="insightsStore.prevInsight()"
            class="flex-1 sm:flex-none flex items-center justify-center gap-1.5 px-4 py-2.5 rounded-xl border border-slate-200/80 dark:border-white/[0.08] bg-white dark:bg-canvas-subtle text-slate-700 dark:text-slate-200 text-xs sm:text-sm font-bold hover:bg-slate-50 dark:hover:bg-canvas-elevated transition-colors shadow-sm active:scale-95"
          >
            <ChevronLeft class="w-4 h-4" />
            <span>{{ $t('insights.prev') }}</span>
          </button>

          <button
            @click="insightsStore.nextInsight()"
            class="flex-1 sm:flex-none flex items-center justify-center gap-1.5 px-5 py-2.5 rounded-xl bg-brand-600 hover:bg-brand-500 text-white text-xs sm:text-sm font-bold transition-all shadow-md shadow-brand-500/20 active:scale-95"
          >
            <span>{{ $t('insights.next') }}</span>
            <ChevronRight class="w-4 h-4" />
          </button>
        </div>
      </div>
    </div>
    </div>
    <!-- AI Generator Modal Dialog (Teleported to Body) -->
    <Teleport to="body">
      <div
        v-if="isGenerateModalOpen"
        class="fixed inset-0 z-50 bg-slate-950/75 backdrop-blur-sm flex items-center justify-center p-3 sm:p-4 animate-in fade-in"
        @click.self="isGenerateModalOpen = false"
      >
        <div class="glass-panel rounded-3xl border border-slate-200/80 dark:border-white/[0.08] max-w-lg w-full max-h-[85dvh] flex flex-col p-5 sm:p-7 shadow-2xl animate-in zoom-in-95 overflow-hidden">
          <div class="flex items-center justify-between shrink-0 mb-4">
            <div class="flex items-center gap-2 font-black text-base sm:text-lg text-slate-900 dark:text-white">
              <Sparkles class="w-5 h-5 text-brand-500" />
              <span>{{ $t('insights.generate_modal_title') }}</span>
            </div>
            <button
              @click="isGenerateModalOpen = false"
              class="p-2 rounded-xl text-slate-400 hover:text-slate-700 dark:hover:text-slate-200 cursor-pointer"
              aria-label="Close generator modal"
            >
              <X class="w-5 h-5" />
            </button>
          </div>

          <div class="flex-1 overflow-y-auto pr-1 space-y-4 min-h-0">
            <p class="text-sm sm:text-base text-slate-500 dark:text-slate-400 leading-relaxed">
              {{ modalDescription }}
            </p>

            <div class="space-y-2">
              <label for="insight-generation-category-button" class="block text-sm sm:text-base font-semibold">{{ $t('categories.selectCategory') }}</label>
              <AppSelect
                id="insight-generation-category"
                v-model="generationCategoryId"
                :options="generationCategoryOptions"
                :placeholder="$t('categories.selectCategory')"
                :aria-label="$t('categories.selectCategory')"
                required
                :invalid="!!generationCategoryId && !generationCategory?.isActive"
                :describedby="!canGenerate ? 'insight-category-help' : undefined"
                :disabled="categoryStore.isLoading || !!categoryStore.error"
                :teleport="false"
                data-testid="insight-category-select"
              />
              <p v-if="!canGenerate" id="insight-category-help" role="status" class="text-sm">{{ categoryMessage }}</p>
              <button v-if="categoryStore.error || !categoryStore.activeCategories.length" type="button" class="text-sm underline" @click="categoryStore.fetchCategories(true)">{{ $t('categories.retry') }}</button>
            </div>
            <div class="space-y-3">
              <input
                v-model="customTopicInput"
                @keyup.enter="handleGenerateSubmit"
                type="text"
                :placeholder="modalPlaceholder"
                class="w-full px-4 py-3 rounded-2xl border border-slate-200/80 dark:border-white/[0.08] bg-slate-50 dark:bg-canvas-elevated text-sm text-slate-900 dark:text-white placeholder:text-slate-400 focus:outline-none focus:border-brand-500 focus:ring-2 focus:ring-brand-500/20 transition-all"
                autofocus
              />

              <!-- Topic Inspiration Chips (Only populates input per Rule 11) -->
              <div v-if="currentSuggestedTopics.length" class="space-y-1.5 pt-1">
                <div class="flex items-center justify-between text-xs text-slate-500 dark:text-slate-400">
                  <span class="font-medium">{{ $t('insights.suggested_topics') }}</span>
                  <button
                    type="button"
                    @click="pickRandomTopic"
                    class="inline-flex items-center gap-1 text-brand-600 dark:text-brand-400 hover:underline font-semibold cursor-pointer"
                  >
                    <Shuffle class="w-3 h-3" />
                    <span>{{ $t('insights.surprise_me') }}</span>
                  </button>
                </div>
                <div class="flex flex-wrap gap-1.5 pt-0.5 max-h-36 overflow-y-auto pr-0.5">
                  <button
                    v-for="chip in currentSuggestedTopics"
                    :key="chip"
                    type="button"
                    @click="customTopicInput = chip"
                    :class="[
                      'px-2.5 py-1 rounded-lg text-xs font-medium transition-all border text-left cursor-pointer',
                      customTopicInput === chip
                        ? 'bg-brand-500/15 text-brand-400 border-brand-500/30 font-bold'
                        : 'bg-slate-100 dark:bg-canvas-subtle text-slate-600 dark:text-slate-300 border-transparent hover:bg-slate-200 dark:hover:bg-canvas-elevated'
                    ]"
                  >
                    {{ chip }}
                  </button>
                </div>
              </div>
            </div>
          </div>

          <div class="shrink-0 pt-4 border-t border-slate-100 dark:border-white/[0.06] flex items-center justify-end gap-3 mt-4">
            <button
              @click="isGenerateModalOpen = false"
              class="px-4 py-2.5 rounded-xl text-sm sm:text-base font-bold whitespace-nowrap shrink-0 text-slate-600 dark:text-slate-400 hover:bg-slate-100 dark:hover:bg-canvas-elevated transition-colors cursor-pointer"
            >
              {{ $t('insights.cancel') }}
            </button>

            <button
              data-testid="generate-insight-submit"
              @click="handleGenerateSubmit"
              :disabled="!canGenerate"
              class="flex items-center gap-2 px-5 py-2.5 rounded-xl bg-brand-600 hover:bg-brand-500 text-white text-sm sm:text-base font-bold whitespace-nowrap shrink-0 shadow-md shadow-brand-500/20 disabled:opacity-50 transition-all cursor-pointer"
            >
              <div v-if="insightsStore.isGenerating" class="w-3.5 h-3.5 border-2 border-white/20 border-t-white rounded-full animate-spin"></div>
              <span>{{ insightsStore.isGenerating ? $t('insights.generating_btn') : $t('insights.generate_btn') }}</span>
            </button>
          </div>
        </div>
      </div>
    </Teleport>
  </div>
</template>

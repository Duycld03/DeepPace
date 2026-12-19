<script setup lang="ts">
import { ref, computed } from 'vue'
import {
  HelpCircle,
  ChevronDown,
  ChevronUp,
  Layers
} from 'lucide-vue-next'
import { useKnowledgeGraphStore } from '~/stores/useKnowledgeGraphStore'
import { NODE_TYPE_COLOR, SM2_STATUS_COLOR, getCategoryPalette } from '~/utils/graphVisualTokens'
import { useCategoryStore } from '~/stores/useCategoryStore'

const store = useKnowledgeGraphStore()
const categoryStore = useCategoryStore()
const { locale } = useI18n()
const categoryItems = computed(() => {
  const representedIds = new Set(store.filteredNodes.filter(node => node.type.toLowerCase() !== 'pillar').map(node => node.categoryId))
  return store.activePillars.filter(category => representedIds.has(category.id)).map(category => {
    const metadata = categoryStore.getCategoryById(category.id) ?? category
    return { id: category.id, label: categoryStore.getCategoryName(metadata, locale.value), isActive: metadata.isActive, color: getCategoryPalette(category.id) }
  })
})
const STORAGE_KEY = 'deeppace_graph_legend_collapsed'

function getInitialCollapsedState(): boolean {
  if (typeof window === 'undefined') return false
  try {
    const saved = localStorage.getItem(STORAGE_KEY)
    if (saved !== null) {
      return saved === 'true'
    }
    return window.innerWidth < 1024
  } catch {
    return false
  }
}

const isCollapsed = ref(getInitialCollapsedState())

function toggleCollapse() {
  isCollapsed.value = !isCollapsed.value
  if (typeof window !== 'undefined') {
    try {
      localStorage.setItem(STORAGE_KEY, String(isCollapsed.value))
    } catch {
      // ignore localStorage error
    }
  }
}

function onHover(type: string | null) {
  store.setHoveredLegendType(type)
}

interface LegendItem {
  type: string
  labelKey: string
  color: string
  shape: string
  hex?: string
}

const entityItems: LegendItem[] = [
  {
    type: 'pillar',
    labelKey: 'graph.legend.pillar',
    color: 'bg-sky-500',
    shape: 'rounded-full w-3.5 h-3.5 ring-2 ring-sky-400/40 shadow-sm shadow-sky-500/40'
  },
  {
    type: 'book',
    labelKey: 'graph.legend.book',
    color: '',
    hex: NODE_TYPE_COLOR.book,
    shape: 'rounded-sm w-3 h-2.5 shadow-sm shadow-indigo-500/30'
  },
  {
    type: 'chunk',
    labelKey: 'graph.legend.chunk',
    color: '',
    hex: NODE_TYPE_COLOR.chunk,
    shape: 'rounded-sm w-2.5 h-2.5 shadow-sm shadow-sky-500/30'
  },
  {
    type: 'highlight',
    labelKey: 'graph.legend.highlight',
    color: '',
    hex: NODE_TYPE_COLOR.highlight,
    shape: 'w-2.5 h-2.5 rotate-45 rounded-[2px] shadow-sm shadow-cyan-500/30'
  }
]

const masteryItems: LegendItem[] = [
  {
    type: 'learning',
    labelKey: 'graph.legend.learning',
    color: '',
    hex: SM2_STATUS_COLOR.learning,
    shape: 'rounded-full w-2 h-2'
  },
  {
    type: 'reviewing',
    labelKey: 'graph.legend.reviewing',
    color: '',
    hex: SM2_STATUS_COLOR.reviewing,
    shape: 'rounded-full w-2 h-2'
  },
  {
    type: 'mastered',
    labelKey: 'graph.legend.mastered',
    color: '',
    hex: SM2_STATUS_COLOR.mastered,
    shape: 'rounded-full w-2 h-2'
  }
]
</script>

<template>
  <div class="pointer-events-auto select-none transition-all duration-300">
    <!-- Collapsed Trigger Pill Button -->
    <button
      v-if="isCollapsed"
      type="button"
      data-testid="legend-expand-btn"
      class="inline-flex items-center gap-2 px-3 py-2 rounded-2xl glass-panel glow-subtle border border-slate-200/90 dark:border-white/[0.08] shadow-lg text-slate-700 dark:text-slate-300 hover:text-brand-500 dark:hover:text-cyber-400 text-xs font-semibold transition-all active:scale-95"
      :title="$t('graph.legend.title')"
      @click="toggleCollapse"
    >
      <HelpCircle class="w-4 h-4 text-brand-500 shrink-0" :stroke-width="1.5" />
      <span class="whitespace-nowrap shrink-0">{{ $t('graph.legend.title') }}</span>
      <ChevronUp class="w-3.5 h-3.5 text-slate-400 shrink-0" :stroke-width="1.5" />
    </button>

    <!-- Expanded Legend Card -->
    <div
      v-else
      data-testid="legend-card"
      class="w-56 rounded-2xl glass-panel p-3 space-y-2.5 text-xs text-slate-700 dark:text-slate-300 glow-subtle border border-slate-200/90 dark:border-white/[0.08]"
    >
      <!-- Header with title & collapse button -->
      <div class="flex items-center justify-between pb-1.5 border-b border-slate-100 dark:border-white/[0.08]">
        <div class="flex items-center gap-1.5 font-bold text-slate-900 dark:text-white tracking-wide">
          <Layers class="w-3.5 h-3.5 text-brand-500 shrink-0" :stroke-width="1.5" />
          <span>{{ $t('graph.legend.title') }}</span>
        </div>
        <button
          type="button"
          data-testid="legend-collapse-btn"
          class="p-1 rounded-lg text-slate-400 hover:text-slate-600 dark:hover:text-slate-200 hover:bg-slate-100 dark:hover:bg-white/[0.08] transition-colors"
          :title="$t('graph.legend.collapse')"
          @click="toggleCollapse"
        >
          <ChevronDown class="w-3.5 h-3.5 shrink-0" :stroke-width="1.5" />
        </button>
      </div>

      <!-- Entity Types Key -->
      <div class="space-y-1.5">
        <div class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
          {{ $t('graph.legend.entities') }}
        </div>
        <div class="flex flex-col gap-1">
          <div
            v-for="item in entityItems"
            :key="item.type"
            :data-testid="`legend-item-${item.type}`"
            :class="[
              'flex items-center gap-2.5 px-2 py-1.5 rounded-lg cursor-pointer transition-all',
              store.hoveredLegendType === item.type
                ? 'bg-brand-50 dark:bg-brand-950/40 text-brand-600 dark:text-brand-400 font-bold'
                : 'hover:bg-slate-100/80 dark:hover:bg-white/[0.06]'
            ]"
            @mouseenter="onHover(item.type)"
            @mouseleave="onHover(null)"
          >
            <div :class="[item.color, item.shape, 'shrink-0']" :style="item.hex ? { backgroundColor: item.hex } : undefined" />
            <span class="text-xs font-medium">{{ $t(item.labelKey) }}</span>
            <span
              v-if="store.stats?.nodeTypeCounts?.[item.type] !== undefined"
              class="ml-auto font-mono-telemetry tabular-nums text-xs text-slate-400 dark:text-slate-500"
            >{{ store.stats?.nodeTypeCounts?.[item.type] }}</span>
          </div>
        </div>
      </div>
      <div v-if="categoryItems.length" class="space-y-1.5 pt-1.5 border-t border-slate-100 dark:border-white/[0.06]">
        <div class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">{{ $t('graph.filters.pillars') }}</div>
        <div v-for="category in categoryItems" :key="category.id" :data-testid="`legend-category-${category.id}`" class="flex items-center gap-2.5 px-2 py-1">
          <span data-category-color class="w-3 h-3 rounded-full shrink-0 border-2" :style="{ backgroundColor: category.color.fill, borderColor: category.color.border }" />
          <span>{{ category.label }}<span v-if="!category.isActive"> ({{ $t('categories.inactive') }})</span></span>
        </div>
      </div>
      <!-- Flashcard Mastery Status Key -->
      <div class="space-y-1.5 pt-1.5 border-t border-slate-100 dark:border-white/[0.06]">
        <div class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
          {{ $t('graph.legend.sm2Status') }}
        </div>
        <div class="flex flex-col gap-1">
          <div
            v-for="item in masteryItems"
            :key="item.type"
            :data-testid="`legend-item-${item.type}`"
            :class="[
              'flex items-center gap-2.5 px-2 py-1.5 rounded-lg cursor-pointer transition-all',
              store.hoveredLegendType === item.type
                ? 'bg-brand-50 dark:bg-brand-950/40 text-brand-600 dark:text-brand-400 font-bold'
                : 'hover:bg-slate-100/80 dark:hover:bg-white/[0.06]'
            ]"
            @mouseenter="onHover(item.type)"
            @mouseleave="onHover(null)"
          >
            <div :class="[item.color, item.shape, 'shrink-0']" :style="item.hex ? { backgroundColor: item.hex } : undefined" />
            <span class="text-xs font-medium">{{ $t(item.labelKey) }}</span>
          </div>
        </div>
      </div>
      <!-- Footer: isolate hint & keyboard shortcut -->
      <div class="flex items-center justify-between pt-1.5 border-t border-slate-100 dark:border-white/[0.06] text-xs text-slate-400 dark:text-slate-500">
        <span class="whitespace-nowrap">{{ $t('graph.legend.isolateHint') }}</span>
        <kbd class="px-1.5 py-0.5 rounded border border-slate-200 dark:border-white/[0.08] bg-slate-50 dark:bg-white/[0.04] font-mono-telemetry text-xs shrink-0">L</kbd>
      </div>
    </div>
  </div>
</template>

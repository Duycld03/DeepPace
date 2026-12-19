<script setup lang="ts">
import { ref, watch, computed, onMounted, useTemplateRef } from 'vue'
import { X, SlidersHorizontal, RotateCcw, Globe, FileText, Layers } from 'lucide-vue-next'
import { useCategoryStore } from '~/stores/useCategoryStore'
import type { components } from '~/types/api.generated'
import { useLibraryFilterDialog } from '~/composables/useLibraryFilterDialog'

export interface CatalogFilterState {
  categoryId?: string
  sourceType?: components['schemas']['SourceType']
  language?: string
}

const props = defineProps<{
  isOpen: boolean
  currentFilters: CatalogFilterState
}>()

const emit = defineEmits<{
  (e: 'close'): void
  (e: 'apply', filters: CatalogFilterState): void
  (e: 'reset'): void
}>()

const dialog = useTemplateRef<HTMLElement>('filter-dialog')
useLibraryFilterDialog(() => props.isOpen, dialog, () => emit('close'))

const { t, locale } = useI18n()
const categoryStore = useCategoryStore()
const localCategory = ref<string | undefined>(undefined)
onMounted(() => categoryStore.ensureCategories())
const localSourceType = ref<components['schemas']['SourceType'] | undefined>(undefined)
const localLanguage = ref<string | undefined>(undefined)

watch(
  () => props.isOpen,
  (open) => {
    if (open) {
      localCategory.value = props.currentFilters.categoryId
      localSourceType.value = props.currentFilters.sourceType
      localLanguage.value = props.currentFilters.language
    }
  },
  { immediate: true }
)

const categories = computed(() => [
  { id: undefined as string | undefined, label: () => t('library.categories.all') },
  ...categoryStore.allCategories.map(cat => ({
    id: cat.id,
    label: () => `${categoryStore.getCategoryName(cat, locale.value)}${cat.isActive ? '' : ` (${t('categories.inactive')})`}`
  }))
])

const sourceTypes = [
  { id: undefined, label: () => t('library.discover.source_all'), icon: FileText },
  { id: 'WebDocUrl' as const, label: () => t('library.discover.source_web'), icon: Globe },
  { id: 'PdfBook' as const, label: () => t('library.discover.source_pdf'), icon: FileText },
  { id: 'MarkdownSeries' as const, label: () => t('library.discover.source_markdown'), icon: Layers }
]

const languages = [
  { id: undefined, label: () => t('library.discover.language_all') },
  { id: 'en', label: () => t('library.language_english') },
  { id: 'vi', label: () => t('library.language_vietnamese') }
]

const pendingFilterCount = computed(() => {
  let count = 0
  if (localCategory.value !== undefined) count++
  if (localSourceType.value !== undefined) count++
  if (localLanguage.value !== undefined && localLanguage.value !== '') count++
  return count
})

function handleReset() {
  localCategory.value = undefined
  localSourceType.value = undefined
  localLanguage.value = undefined
  emit('reset')
}

function handleApply() {
  const payload: CatalogFilterState = {
    categoryId: localCategory.value,
    sourceType: localSourceType.value,
    language: localLanguage.value
  }
  emit('apply', payload)
  emit('close')
}

function handleBackdropClick(e: MouseEvent) {
  if (e.target === e.currentTarget) {
    emit('close')
  }
}
</script>

<template>
  <Teleport to="body">
    <div
      v-if="isOpen"
      class="fixed inset-0 z-50 flex items-center justify-center p-4 sm:p-6 bg-slate-950/60 backdrop-blur-sm animate-in fade-in duration-200"
      @click="handleBackdropClick"
    >
      <div
        ref="filter-dialog"
        class="w-full max-w-xl rounded-3xl glass-panel text-slate-900 dark:text-white shadow-2xl p-5 sm:p-6 space-y-6 max-h-[90vh] overflow-y-auto animate-in zoom-in-95 duration-200"
        role="dialog"
        aria-modal="true"
        :aria-label="$t('library.discover.filter_modal_title')"
      >
        <!-- Modal Header -->
        <div class="flex items-center justify-between border-b border-slate-100 dark:border-white/[0.08] pb-4">
          <div class="flex items-center gap-2.5">
            <div class="w-9 h-9 rounded-2xl bg-brand-500/10 text-brand-600 dark:text-brand-400 border border-brand-500/20 flex items-center justify-center">
              <SlidersHorizontal class="w-4 h-4" />
            </div>
            <div>
              <h2 class="text-base font-bold text-slate-900 dark:text-white">
                {{ $t('library.discover.filter_modal_title') }}
              </h2>
              <p class="text-sm sm:text-base text-slate-500 dark:text-slate-400">
                {{ $t('library.discover.filter_modal_subtitle') }}
              </p>
            </div>
          </div>

          <button
            type="button"
            data-testid="catalog-filter-modal-close-btn"
            :aria-label="$t('common.close')"
            @click="emit('close')"
            class="p-2 rounded-xl text-slate-400 hover:text-slate-600 dark:hover:text-slate-200 hover:bg-slate-100 dark:hover:bg-slate-800 transition-colors cursor-pointer"
          >
            <X class="w-5 h-5" />
          </button>
        </div>

        <!-- Section 1: Categories -->
        <div class="space-y-2.5">
          <label class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
            {{ $t('library.category_label') }}
          </label>
          <div v-if="categoryStore.error" role="alert" class="text-sm text-red-600 dark:text-red-400">
            {{ $t('categories.metadataUnavailable') }}
            <button type="button" :disabled="categoryStore.isLoading" class="underline ml-2" @click="categoryStore.ensureCategories()">{{ $t('categories.retry') }}</button>
          </div>
          <div class="flex flex-wrap items-center gap-2">
            <button
              v-for="cat in categories"
              :key="String(cat.id)"
              type="button"
              @click="localCategory = cat.id"
              :class="[
                'max-w-full shrink-0 px-3.5 py-1.5 rounded-xl text-sm sm:text-base font-semibold border transition-colors duration-150 text-center whitespace-nowrap cursor-pointer',
                localCategory === cat.id
                  ? 'bg-brand-600 text-white font-bold border-transparent shadow-sm'
                  : 'bg-slate-50 dark:bg-canvas-subtle text-slate-600 dark:text-slate-400 border-slate-200/80 dark:border-white/[0.06] hover:bg-slate-100 dark:hover:bg-white/[0.04]'
              ]"
            >
              <span class="block truncate" :title="cat.label()">{{ cat.label() }}</span>
            </button>
          </div>
        </div>

        <!-- Section 2: Source Type -->
        <div class="space-y-2.5">
          <label class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
            {{ $t('library.discover.source_type_label') }}
          </label>
          <div class="flex flex-wrap items-center gap-2">
            <button
              v-for="src in sourceTypes"
              :key="String(src.id)"
              type="button"
              @click="localSourceType = src.id"
              :class="[
                'inline-flex items-center gap-1.5 shrink-0 px-3.5 py-1.5 rounded-xl text-sm sm:text-base font-semibold border transition-colors duration-150 text-center whitespace-nowrap cursor-pointer',
                localSourceType === src.id
                  ? 'bg-brand-600 text-white font-bold border-transparent shadow-sm'
                  : 'bg-slate-50 dark:bg-canvas-subtle text-slate-600 dark:text-slate-400 border-slate-200/80 dark:border-white/[0.06] hover:bg-slate-100 dark:hover:bg-white/[0.04]'
              ]"
            >
              <component :is="src.icon" class="w-3.5 h-3.5 shrink-0" />
              <span>{{ src.label() }}</span>
            </button>
          </div>
        </div>

        <!-- Section 3: Language -->
        <div class="space-y-2.5">
          <label class="text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
            {{ $t('library.discover.language_filter') }}
          </label>
          <div class="flex flex-wrap items-center gap-2">
            <button
              v-for="lang in languages"
              :key="String(lang.id)"
              type="button"
              @click="localLanguage = lang.id"
              :class="[
                'shrink-0 px-3.5 py-1.5 rounded-xl text-sm sm:text-base font-semibold border transition-colors duration-150 text-center whitespace-nowrap cursor-pointer',
                (localLanguage === lang.id || (lang.id === undefined && !localLanguage))
                  ? 'bg-brand-600 text-white font-bold border-transparent shadow-sm'
                  : 'bg-slate-50 dark:bg-canvas-subtle text-slate-600 dark:text-slate-400 border-slate-200/80 dark:border-white/[0.06] hover:bg-slate-100 dark:hover:bg-white/[0.04]'
              ]"
            >
              <span>{{ lang.label() }}</span>
            </button>
          </div>
        </div>

        <!-- Footer Actions -->
        <div class="flex flex-wrap items-center justify-between pt-4 border-t border-slate-100 dark:border-white/[0.08] gap-3">
          <button
            type="button"
            data-testid="catalog-filter-modal-reset-btn"
            @click="handleReset"
            class="inline-flex items-center gap-1.5 px-3 sm:px-4 py-2 rounded-2xl text-xs sm:text-sm font-semibold text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white hover:bg-slate-100 dark:hover:bg-slate-800 transition-colors cursor-pointer whitespace-nowrap shrink-0"
          >
            <RotateCcw class="w-3.5 h-3.5" />
            <span>{{ $t('review.reset_filters') }}</span>
          </button>

          <div class="flex items-center gap-2 shrink-0">
            <button
              type="button"
              data-testid="catalog-filter-modal-cancel-btn"
              @click="emit('close')"
              class="px-3 sm:px-4 py-2 rounded-2xl text-xs sm:text-sm font-semibold text-slate-600 dark:text-slate-400 hover:bg-slate-100 dark:hover:bg-slate-800 transition-colors cursor-pointer whitespace-nowrap shrink-0"
            >
              {{ $t('common.cancel') }}
            </button>

            <button
              type="button"
              data-testid="catalog-filter-modal-apply-btn"
              @click="handleApply"
              class="inline-flex items-center gap-1.5 px-4 sm:px-5 py-2 rounded-2xl text-xs sm:text-sm font-bold bg-brand-600 hover:bg-brand-500 text-white transition-all shadow-sm cursor-pointer whitespace-nowrap shrink-0"
            >
              <span>{{ $t('review.apply_filters') }}</span>
              <span
                v-if="pendingFilterCount > 0"
                class="px-1.5 py-0.2 rounded-full text-xs font-bold bg-white/20 text-white"
              >
                {{ pendingFilterCount }}
              </span>
            </button>
          </div>
        </div>
      </div>
    </div>
  </Teleport>
</template>

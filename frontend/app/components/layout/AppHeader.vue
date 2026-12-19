<script setup lang="ts">
import { ref, computed, watch, onUnmounted } from 'vue'
import {
  LogOut,
  Menu,
  X,
  Search
} from 'lucide-vue-next'
import AppLogo from '~/components/common/AppLogo.vue'
import { useEventListener } from '@vueuse/core'
import StreakBadge from '~/components/common/StreakBadge.vue'
import ThemeToggle from '~/components/common/ThemeToggle.vue'
import LocaleSelector from '~/components/common/LocaleSelector.vue'
import { useAuthStore } from '~/stores/useAuthStore'
import { useDailyFocusStore } from '~/stores/useDailyFocusStore'
import { useNavigationMenu } from '~/composables/useNavigationMenu'
import { useCommandPalette } from '~/composables/useCommandPalette'

const authStore = useAuthStore()
const focusStore = useDailyFocusStore()
const isMobileNavOpen = ref(false)
const commandPalette = useCommandPalette()


const currentStreak = computed(() => focusStore.data?.currentStreak ?? 0)
const freezeCredits = computed(() => focusStore.data?.freezeCreditsRemaining ?? 2)

const { navGroups, isLinkActive } = useNavigationMenu()

useEventListener(window, 'keydown', (event: KeyboardEvent) => {
  if (event.key === 'Escape' && isMobileNavOpen.value) {
    isMobileNavOpen.value = false
  }
})

watch(isMobileNavOpen, (open) => {
  if (typeof document !== 'undefined') {
    if (open) {
      document.body.style.overflow = 'hidden'
      document.body.style.touchAction = 'none'
    } else {
      document.body.style.overflow = ''
      document.body.style.touchAction = ''
    }
  }
})

onUnmounted(() => {
  if (typeof document !== 'undefined') {
    document.body.style.overflow = ''
    document.body.style.touchAction = ''
  }
})
</script>

<template>
  <header class="h-14 sm:h-15 border-b border-slate-200/80 dark:border-white/[0.08] bg-white/95 dark:bg-canvas/80 backdrop-blur-md sticky top-0 z-40 px-3 sm:px-6 flex items-center justify-between transition-colors duration-200">
    <!-- Brand & Mobile Hamburger -->
    <div class="flex items-center gap-2 sm:gap-4 shrink-0">
      <!-- Mobile Menu Button -->
      <button
        @click="isMobileNavOpen = true"
        class="md:hidden p-1.5 sm:p-2 rounded-xl text-slate-600 dark:text-slate-300 hover:bg-slate-100 dark:hover:bg-canvas-elevated transition-colors"
        title="Open Navigation Menu"
        aria-label="Open Navigation Menu"
      >
        <Menu class="w-5 h-5" :stroke-width="1.5" />
      </button>

      <NuxtLink to="/" class="flex items-center gap-2 font-bold tracking-tight hover:opacity-90 transition-opacity">
        <AppLogo size="md" id-prefix="header-logo" class="w-7 h-7 sm:w-8 sm:h-8" />
        <span class="hidden sm:inline text-base sm:text-lg font-black tracking-tight bg-gradient-to-r from-slate-900 via-slate-800 to-brand-600 dark:from-white dark:via-slate-100 dark:to-slate-400 bg-clip-text text-transparent">DeepPace</span>
      </NuxtLink>

      <!-- Mobile Quick Search Trigger -->
      <button
        @click="commandPalette.open()"
        class="sm:hidden p-1.5 rounded-lg text-slate-500 dark:text-slate-400 hover:bg-slate-100 dark:hover:bg-canvas-elevated transition-colors"
        :title="$t('command_palette.trigger_placeholder_short')"
        aria-label="Open Command Palette"
      >
        <Search class="w-4 h-4" :stroke-width="1.5" />
      </button>

      <span v-if="focusStore.data?.pacer?.totalChunks || focusStore.data?.documentChunk" class="hidden lg:inline-flex items-center px-3 py-1 rounded-full text-xs font-semibold bg-slate-100 dark:bg-canvas-subtle border border-slate-200 dark:border-white/[0.08] text-slate-800 dark:text-slate-200">
        <span>
          {{ $t('dashboard.active_slice_badge', { current: focusStore.data?.pacer?.currentChunkOrder || focusStore.data?.documentChunk?.chunkOrder || 1, total: focusStore.data?.pacer?.totalChunks || 1 }) }}
        </span>
      </span>
    </div>

    <!-- Centered ⌘K Quick Jump Trigger (Desktop & Tablet) -->
    <div class="hidden sm:flex items-center flex-1 max-w-md mx-3 lg:mx-8">
      <button
        @click="commandPalette.open()"
        type="button"
        class="w-full flex items-center justify-between gap-3 px-3.5 py-1.5 rounded-xl text-xs text-slate-500 dark:text-slate-400 bg-slate-100/90 dark:bg-canvas-subtle hover:bg-slate-200/70 dark:hover:bg-canvas-elevated border border-slate-200/80 dark:border-white/[0.08] transition-all shadow-sm group"
        :title="$t('command_palette.trigger_placeholder')"
        aria-label="Open Command Palette"
      >
        <span class="flex items-center gap-2 truncate">
          <Search class="w-3.5 h-3.5 text-slate-400 dark:text-slate-500 group-hover:text-brand-500 transition-colors shrink-0" :stroke-width="1.5" />
          <span class="truncate">{{ $t('command_palette.trigger_placeholder') }}</span>
        </span>
        <kbd class="hidden md:inline-flex items-center gap-0.5 px-1.5 py-0.5 rounded text-xs font-mono font-medium text-slate-500 dark:text-slate-400 bg-white dark:bg-white/10 border border-slate-200 dark:border-white/[0.08] shrink-0">
          ⌘K
        </kbd>
      </button>
    </div>

    <!-- Header Actions -->
    <div class="flex items-center gap-1.5 sm:gap-3 shrink-0">
      <StreakBadge :streak="currentStreak" :freeze-credits="freezeCredits" />
      <LocaleSelector />
      <ThemeToggle />

      <!-- User Profile / Auth Status -->
      <div v-if="authStore.isLoggedIn" class="flex items-center gap-1 sm:gap-2 pl-1.5 sm:pl-3 border-l border-slate-200/80 dark:border-white/[0.08]">
        <NuxtLink
          to="/settings?tab=profile"
          class="flex items-center gap-2 p-1 rounded-xl hover:bg-slate-100 dark:hover:bg-canvas-elevated transition-colors group"
          title="View Profile & Settings"
        >
          <div class="w-7 h-7 sm:w-8 sm:h-8 rounded-full bg-brand-100 dark:bg-brand-500/20 border border-brand-200 dark:border-brand-500/30 flex items-center justify-center text-xs font-bold text-brand-800 dark:text-brand-300 shadow-sm group-hover:scale-105 transition-transform">
            {{ (authStore.user?.name || 'U').charAt(0).toUpperCase() }}
          </div>
          <span class="text-xs font-bold text-slate-800 dark:text-slate-200 hidden md:inline group-hover:text-brand-600 dark:group-hover:text-brand-400 transition-colors max-w-[120px] truncate">
            {{ authStore.user?.name || 'User' }}
          </span>
        </NuxtLink>

        <button
          @click="authStore.logout()"
          class="hidden sm:inline-flex p-2 rounded-xl text-slate-500 dark:text-slate-400 hover:text-rose-600 dark:hover:text-rose-400 hover:bg-rose-50 dark:hover:bg-rose-500/10 transition-colors"
          title="Sign Out"
        >
          <LogOut class="w-4 h-4" :stroke-width="1.5" />
        </button>
      </div>

      <NuxtLink
        v-else
        to="/login"
        class="text-xs font-semibold px-2.5 sm:px-4 py-1.5 sm:py-2 rounded-xl bg-brand-600 hover:bg-brand-500 text-white transition-all shadow-md shadow-brand-500/20 active:scale-95 shrink-0"
      >
        {{ $t('nav.login') }}
      </NuxtLink>
    </div>

    <!-- Mobile Slide-Out Navigation Drawer (Teleported to Body) -->
    <Teleport to="body">
      <div
        v-if="isMobileNavOpen"
        class="md:hidden fixed inset-0 z-50 bg-slate-950/75 backdrop-blur-sm touch-none animate-in fade-in"
        @click.self="isMobileNavOpen = false"
      >
        <div
          class="fixed inset-y-0 left-0 z-50 w-[85%] max-w-xs bg-white/95 dark:bg-canvas-subtle/95 backdrop-blur-md h-full min-h-[100dvh] flex flex-col justify-between p-5 sm:p-6 shadow-2xl border-r border-slate-200/80 dark:border-white/[0.08] animate-in slide-in-from-left duration-200 pb-[max(1.25rem,env(safe-area-inset-bottom))]"
          data-testid="mobile-nav-drawer"
        >
          <!-- Drawer Header -->
          <div class="shrink-0 flex items-center justify-between pb-4 border-b border-slate-200/80 dark:border-white/[0.08]">
            <NuxtLink
              to="/"
              @click="isMobileNavOpen = false"
              class="flex items-center gap-2.5 font-bold tracking-tight hover:opacity-90 transition-opacity"
            >
              <AppLogo size="md" id-prefix="mobile-drawer-logo" class="w-8 h-8" />
              <span
                data-testid="mobile-nav-title"
                class="text-base sm:text-lg font-black tracking-tight bg-gradient-to-r from-slate-900 via-slate-800 to-brand-600 dark:from-white dark:via-slate-100 dark:to-slate-400 bg-clip-text text-transparent"
              >DeepPace</span>
            </NuxtLink>
            <button
              @click="isMobileNavOpen = false"
              class="p-2 rounded-xl text-slate-400 hover:text-slate-900 dark:hover:text-white hover:bg-slate-100 dark:hover:bg-white/[0.06] transition-colors"
              aria-label="Close menu"
            >
              <X class="w-5 h-5" :stroke-width="1.5" />
            </button>
          </div>

          <!-- Navigation Links (Scrollable) -->
          <div class="flex-1 overflow-y-auto min-h-0 py-4 -mx-1 px-1 overscroll-contain">
            <nav class="space-y-4">
              <div v-for="group in navGroups" :key="group.titleKey" class="space-y-0.5">
                <!-- Category Header -->
                <div class="px-3.5 py-1 text-xs font-bold uppercase tracking-wider text-slate-400 dark:text-slate-500">
                  {{ $t(group.titleKey) }}
                </div>

                <NuxtLink
                  v-for="link in group.links"
                  :key="link.path"
                  :to="link.path"
                  custom
                  v-slot="{ navigate, href }"
                >
                  <a
                    :href="href ?? undefined"
                    @click="navigate(); isMobileNavOpen = false"
                    :class="[
                      'flex items-center gap-3 px-3.5 py-2.5 rounded-xl text-sm transition-colors border-l-2',
                      isLinkActive(link.path)
                        ? 'bg-brand-500/10 dark:bg-white/[0.06] text-brand-600 dark:text-white font-semibold border-brand-500 shadow-sm'
                        : 'border-transparent text-slate-600 dark:text-slate-400 hover:bg-slate-100/70 dark:hover:bg-white/[0.04] hover:text-slate-900 dark:hover:text-slate-100 font-medium'
                    ]"
                  >
                    <component
                      :is="link.icon"
                      :class="[
                        'w-4 h-4 transition-colors shrink-0',
                        isLinkActive(link.path) ? 'text-brand-600 dark:text-brand-400' : 'text-slate-400 dark:text-slate-500'
                      ]"
                      :stroke-width="1.5"
                    />
                    <span class="whitespace-nowrap">{{ $t(link.name) }}</span>
                  </a>
                </NuxtLink>
              </div>
            </nav>
          </div>

          <!-- Drawer Footer (Fixed Pinned) -->
          <div class="shrink-0 pt-4 border-t border-slate-200/80 dark:border-white/[0.08] space-y-3 pb-[max(1rem,env(safe-area-inset-bottom))]">
            <div v-if="authStore.isLoggedIn && authStore.user" class="flex items-center justify-between p-3 rounded-2xl bg-slate-100/90 dark:bg-canvas-elevated/80 border border-slate-200/80 dark:border-white/[0.06]">
              <div class="flex items-center gap-2.5 min-w-0 pr-2">
                <div class="w-8 h-8 rounded-full bg-brand-600 text-white flex items-center justify-center font-bold text-xs shadow-sm shrink-0">
                  {{ authStore.user.name.charAt(0).toUpperCase() }}
                </div>
                <span class="text-xs font-bold text-slate-900 dark:text-white truncate">
                  {{ authStore.user.name }}
                </span>
              </div>
              <button
                @click="authStore.logout(); isMobileNavOpen = false"
                class="inline-flex items-center gap-1 text-xs font-semibold px-2 py-1 rounded-lg text-rose-600 dark:text-rose-400 hover:bg-rose-50 dark:hover:bg-rose-950/40 transition-colors shrink-0"
                :title="$t('nav.logout')"
              >
                <LogOut class="w-3.5 h-3.5" :stroke-width="1.5" />
                <span>{{ $t('nav.logout') }}</span>
              </button>
            </div>

            <NuxtLink
              v-else
              to="/login"
              @click="isMobileNavOpen = false"
              class="flex items-center justify-center gap-2 w-full py-3 rounded-xl bg-brand-600 hover:bg-brand-500 text-white text-xs font-bold shadow-md shadow-brand-500/20 active:scale-95 transition-all"
            >
              {{ $t('nav.login') }}
            </NuxtLink>
          </div>
        </div>
      </div>
    </Teleport>
  </header>
</template>

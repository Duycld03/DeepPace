<script setup lang="ts">
import { ref, computed, onMounted, onBeforeUnmount, watch } from 'vue'
import { useIntervalFn } from '@vueuse/core'
import {
  AlertCircle,
  ArrowLeft,
  Eye,
  EyeOff
} from 'lucide-vue-next'
import AppLogo from '~/components/common/AppLogo.vue'
import ThemeToggle from '~/components/common/ThemeToggle.vue'
import LocaleSelector from '~/components/common/LocaleSelector.vue'
import { useApiError } from '~/composables/useApiError'
import { safeUserReturnPath } from '~/utils/adminRoutes'
import { useAuthStore } from '~/stores/useAuthStore'

const authStore = useAuthStore()
const route = useRoute()
const config = useRuntimeConfig()
const { t, locale } = useI18n()
const { formatError } = useApiError()
const toast = useToast()

const authMode = ref<'login' | 'register' | 'forgot-password'>('login')
const email = ref('')
const password = ref('')
const confirmPassword = ref('')
const name = ref('')
const showPassword = ref(false)
const showConfirmPassword = ref(false)
const rememberSession = ref(true)
const isLoading = ref(false)
const errorMessage = ref('')

// Two-step OTP sub-flow state (register verify / password reset)
const RESEND_COOLDOWN_SECONDS = 60
const otpStep = ref(false)
const pendingEmail = ref('')
const otpCode = ref('')
const resendCooldown = ref(0)

const { pause: pauseResendTimer, resume: resumeResendTimer } = useIntervalFn(() => {
  if (resendCooldown.value > 0) {
    resendCooldown.value -= 1
  } else {
    pauseResendTimer()
  }
}, 1000, { immediate: false })

function startResendCooldown() {
  resendCooldown.value = RESEND_COOLDOWN_SECONDS
  resumeResendTimer()
}

const hasGoogleClientId = computed(() => Boolean(config.public.googleClientId))
const showGoogleAuth = computed(() => !otpStep.value && authMode.value !== 'forgot-password' && hasGoogleClientId.value)

const formTitle = computed(() => {
  if (otpStep.value) {
    return authMode.value === 'register' ? t('auth.otp_verify_title') : t('auth.otp_reset_title')
  }
  if (authMode.value === 'login') return t('auth.welcome_title')
  if (authMode.value === 'register') return t('auth.register_title')
  return t('auth.recover_cockpit_title')
})

const formSubtitle = computed(() => {
  if (otpStep.value) {
    return t('auth.otp_sent_notice', { email: pendingEmail.value })
  }
  if (authMode.value === 'register') return t('auth.register_subtitle')
  if (authMode.value === 'forgot-password') return t('auth.recover_cockpit_subtitle')
  return t('auth.welcome_subtitle')
})

const submitLabel = computed(() => {
  if (otpStep.value) {
    return authMode.value === 'register' ? t('auth.otp_verify_btn') : t('auth.otp_reset_btn')
  }
  if (authMode.value === 'forgot-password') return t('auth.send_recovery_link_btn')
  if (authMode.value === 'register') return t('auth.submit_register')
  return t('auth.submit_sign_in')
})

const isRegisterBase = computed(() => authMode.value === 'register' && !otpStep.value)

function getRedirectTarget() {
  return safeUserReturnPath(route.query?.redirect, '/today')
}

async function setAuthMode(mode: 'login' | 'register' | 'forgot-password') {
  authMode.value = mode
  errorMessage.value = ''
  confirmPassword.value = ''
  showPassword.value = false
  showConfirmPassword.value = false
  resetOtpState()
}

function resetOtpState() {
  otpStep.value = false
  pendingEmail.value = ''
  otpCode.value = ''
  resendCooldown.value = 0
  pauseResendTimer()
}

function cancelOtpStep() {
  otpStep.value = false
  otpCode.value = ''
  errorMessage.value = ''
  resendCooldown.value = 0
  pauseResendTimer()
}

onMounted(async () => {
  authStore.init()
  if (authStore.isLoggedIn) {
    navigateTo(getRedirectTarget())
    return
  }

  const refreshCookie = useCookie<string | null>('refreshToken')
  if (authStore.token || refreshCookie.value) {
    const refreshed = await authStore.tryRefreshToken()
    if (refreshed && authStore.isLoggedIn) {
      navigateTo(getRedirectTarget())
      return
    }
  }

  ensureGoogleScriptLoaded()
})

onBeforeUnmount(() => {
  cleanupGoogleScriptListener()
  stopGooglePoll()
})

watch(() => authStore.isLoggedIn, (loggedIn) => {
  if (loggedIn) {
    navigateTo(getRedirectTarget())
  }
})

// Narrow SDK surface matching Google's Identity/OAuth JavaScript references.
interface GoogleCredentialResponse {
  credential: string
  select_by: string
  state?: string
}
interface GoogleTokenResponse {
  access_token?: string
  error?: string
}
interface GoogleTokenClient {
  requestAccessToken(config?: { prompt?: string }): void
}
interface GoogleIdentitySdk {
  accounts?: {
    oauth2?: {
      initTokenClient(config: {
        client_id: string
        scope: string
        callback: (response: GoogleTokenResponse) => void
      }): GoogleTokenClient
    }
    id?: {
      initialize(config: {
        client_id: string
        callback: (response: GoogleCredentialResponse) => void
        auto_select?: boolean
        cancel_on_tap_outside?: boolean
      }): void
      prompt(): void
    }
  }
}

function getGoogleSdk(): GoogleIdentitySdk | undefined {
  return (window as Window & { google?: GoogleIdentitySdk }).google
}

function getGoogleErrorDetail(error: unknown): string | undefined {
  if (!error || typeof error !== 'object') return
  const data = 'data' in error ? error.data : undefined
  const response = 'response' in error ? error.response : undefined
  const responseData = response && typeof response === 'object' && '_data' in response ? response._data : undefined
  const detail = data && typeof data === 'object' && 'detail' in data ? data.detail : undefined
  const responseDetail = responseData && typeof responseData === 'object' && 'detail' in responseData ? responseData.detail : undefined
  return typeof detail === 'string' && detail ? detail : typeof responseDetail === 'string' ? responseDetail : undefined
}

let tokenClient: GoogleTokenClient | null = null

function initGoogleAuth(): GoogleTokenClient | null {
  if (typeof window === 'undefined') return null
  if (!config.public.googleClientId) {
    console.warn('[DeepPace Auth] Google Client ID is not configured. Google Sign-In is disabled.')
    return null
  }
  const google = getGoogleSdk()
  if (google?.accounts?.oauth2) {
    try {
      tokenClient = google.accounts.oauth2.initTokenClient({
        client_id: config.public.googleClientId,
        scope: 'openid email profile',
        callback: async (tokenResponse) => {
          if (tokenResponse?.access_token) {
            isLoading.value = true
            try {
              await authStore.googleLogin(tokenResponse.access_token)
              toast.success(t('auth.toast_google_success'))
              await navigateTo(getRedirectTarget())
            } catch (err: unknown) {
              const rawError = getGoogleErrorDetail(err)
              console.error('[DeepPace Auth] Google login failed:', err, rawError)
              const formatted = formatError(err, 'auth.toast_google_failed')
              errorMessage.value = rawError ? `${formatted} (${rawError})` : formatted
              toast.error(errorMessage.value)
            } finally {
              isLoading.value = false
            }
          } else if (tokenResponse?.error) {
            console.warn('[DeepPace Auth] Google OAuth error:', tokenResponse.error)
          }
        }
      })
    } catch (e) {
      console.warn('[DeepPace Auth] OAuth2 initTokenClient failed:', e)
    }
  }

  if (google?.accounts?.id) {
    try {
      google.accounts.id.initialize({
        client_id: config.public.googleClientId,
        callback: handleGoogleCredentialResponse,
        auto_select: false,
        cancel_on_tap_outside: true
      })
    } catch (err) {
      console.warn('Google Identity initialization failed:', err)
    }
  }
  return tokenClient
}

const GOOGLE_GSI_SCRIPT_SRC = 'https://accounts.google.com/gsi/client'
let googleScriptEl: HTMLScriptElement | null = null

function handleGoogleScriptLoad() {
  stopGooglePoll()
  initGoogleAuth()
}

function cleanupGoogleScriptListener() {
  if (googleScriptEl) {
    googleScriptEl.removeEventListener('load', handleGoogleScriptLoad)
    googleScriptEl = null
  }
}

function ensureGoogleScriptLoaded() {
  if (typeof window === 'undefined' || typeof document === 'undefined') return
  if (!config.public.googleClientId) {
    initGoogleAuth()
    return
  }

  const google = getGoogleSdk()
  if (google?.accounts?.oauth2 || google?.accounts?.id) {
    initGoogleAuth()
    return
  }

  let script = document.querySelector<HTMLScriptElement>(`script[src="${GOOGLE_GSI_SCRIPT_SRC}"]`)
  if (!script) {
    script = document.createElement('script')
    script.src = GOOGLE_GSI_SCRIPT_SRC
    script.async = true
    script.defer = true
    document.head.appendChild(script)
  }

  cleanupGoogleScriptListener()
  googleScriptEl = script
  script.addEventListener('load', handleGoogleScriptLoad)
  googlePollAttempts = 0
  startGooglePoll()
}

let googlePollAttempts = 0
const { pause: stopGooglePoll, resume: startGooglePoll } = useIntervalFn(() => {
  googlePollAttempts++
  if (typeof window !== 'undefined' && (getGoogleSdk()?.accounts?.oauth2 || getGoogleSdk()?.accounts?.id)) {
    stopGooglePoll()
    initGoogleAuth()
  } else if (googlePollAttempts >= 50) {
    stopGooglePoll()
  }
}, 200, { immediate: false })

function triggerGoogleSignIn() {
  if (tokenClient) {
    tokenClient.requestAccessToken({ prompt: 'select_account' })
    return
  }

  const google = getGoogleSdk()
  if (google?.accounts?.oauth2 && config.public.googleClientId) {
    const initializedClient = initGoogleAuth()
    if (initializedClient) {
      initializedClient.requestAccessToken({ prompt: 'select_account' })
      return
    }
  }

  if (google?.accounts?.id && config.public.googleClientId) {
    try {
      google.accounts.id.prompt()
      return
    } catch (err) {
      console.warn('Google One Tap prompt failed to display:', err)
    }
  }

  toast.info(t('auth.toast_google_failed'))
}

async function handleGoogleCredentialResponse(response: GoogleCredentialResponse) {
  if (!response?.credential) return

  isLoading.value = true
  try {
    await authStore.googleLogin(response.credential)
    toast.success(t('auth.toast_google_success'))
    await navigateTo(getRedirectTarget())
  } catch (err: unknown) {
    const rawError = getGoogleErrorDetail(err)
    console.error('[DeepPace Auth] Google login failed:', err, rawError)
    const formatted = formatError(err, 'auth.toast_google_failed')
    errorMessage.value = rawError ? `${formatted} (${rawError})` : formatted
    toast.error(errorMessage.value)
  } finally {
    isLoading.value = false
  }
}

async function handleSubmit() {
  errorMessage.value = ''

  if (otpStep.value) {
    await handleOtpSubmit()
    return
  }
  if (authMode.value === 'forgot-password') {
    await handleForgotRequest()
    return
  }
  if (authMode.value === 'register') {
    await handleRegisterRequest()
    return
  }
  await handleLogin()
}

async function handleLogin() {
  if (!email.value || !password.value) {
    errorMessage.value = t('auth.toast_enter_credentials')
    toast.error(t('auth.toast_enter_credentials'))
    return
  }
  isLoading.value = true
  try {
    await authStore.login(email.value, password.value, rememberSession.value)
    toast.success(t('auth.toast_login_success'))
    await navigateTo(getRedirectTarget())
  } catch (err: unknown) {
    const formatted = formatError(err, 'auth.toast_auth_failed')
    errorMessage.value = formatted
    toast.error(formatted)
  } finally {
    isLoading.value = false
  }
}

async function handleRegisterRequest() {
  if (!email.value || !password.value) {
    errorMessage.value = t('auth.toast_enter_credentials')
    toast.error(t('auth.toast_enter_credentials'))
    return
  }
  if (!name.value.trim()) {
    errorMessage.value = t('auth.toast_name_required')
    toast.error(t('auth.toast_name_required'))
    return
  }
  if (password.value.length < 8) {
    const formatted = t('api_errors.AUTH_PASSWORD_TOO_SHORT')
    errorMessage.value = formatted
    toast.error(formatted)
    return
  }
  if (password.value !== confirmPassword.value) {
    errorMessage.value = t('auth.toast_passwords_mismatch')
    toast.error(t('auth.toast_passwords_mismatch'))
    return
  }
  isLoading.value = true
  try {
    await authStore.registerRequest(email.value, password.value, name.value, locale.value)
    enterOtpStep(email.value)
    toast.success(t('auth.toast_otp_sent'))
  } catch (err: unknown) {
    const formatted = formatError(err, 'auth.toast_auth_failed')
    errorMessage.value = formatted
    toast.error(formatted)
  } finally {
    isLoading.value = false
  }
}

async function handleForgotRequest() {
  if (!email.value) {
    errorMessage.value = t('auth.toast_enter_credentials')
    toast.error(t('auth.toast_enter_credentials'))
    return
  }
  isLoading.value = true
  try {
    await authStore.forgotPassword(email.value)
    password.value = ''
    confirmPassword.value = ''
    enterOtpStep(email.value)
    toast.success(t('auth.toast_reset_code_sent'))
  } catch (err: unknown) {
    const formatted = formatError(err, 'auth.toast_auth_failed')
    errorMessage.value = formatted
    toast.error(formatted)
  } finally {
    isLoading.value = false
  }
}

function enterOtpStep(targetEmail: string) {
  pendingEmail.value = targetEmail
  otpCode.value = ''
  otpStep.value = true
  startResendCooldown()
}

async function handleOtpSubmit() {
  if (!/^\d{6}$/.test(otpCode.value.trim())) {
    errorMessage.value = t('auth.otp_code_required')
    toast.error(t('auth.otp_code_required'))
    return
  }
  if (authMode.value === 'forgot-password') {
    if (password.value.length < 8) {
      const formatted = t('api_errors.AUTH_PASSWORD_TOO_SHORT')
      errorMessage.value = formatted
      toast.error(formatted)
      return
    }
    if (password.value !== confirmPassword.value) {
      errorMessage.value = t('auth.toast_passwords_mismatch')
      toast.error(t('auth.toast_passwords_mismatch'))
      return
    }
  }
  isLoading.value = true
  try {
    if (authMode.value === 'register') {
      await authStore.registerVerify(pendingEmail.value, otpCode.value.trim(), rememberSession.value)
      toast.success(t('auth.toast_register_success'))
      await navigateTo(getRedirectTarget())
    } else {
      await authStore.resetPassword(pendingEmail.value, otpCode.value.trim(), password.value)
      toast.success(t('auth.toast_password_reset_success'))
      email.value = pendingEmail.value
      password.value = ''
      confirmPassword.value = ''
      await setAuthMode('login')
    }
  } catch (err: unknown) {
    const formatted = formatError(err, 'auth.toast_auth_failed')
    errorMessage.value = formatted
    toast.error(formatted)
  } finally {
    isLoading.value = false
  }
}

async function handleResend() {
  if (resendCooldown.value > 0 || !pendingEmail.value) return
  isLoading.value = true
  try {
    const purpose = authMode.value === 'register' ? 'EmailVerification' : 'PasswordReset'
    await authStore.resendOtp(pendingEmail.value, purpose)
    startResendCooldown()
    toast.success(t('auth.toast_otp_resent'))
  } catch (err: unknown) {
    const formatted = formatError(err, 'auth.toast_auth_failed')
    errorMessage.value = formatted
    toast.error(formatted)
  } finally {
    isLoading.value = false
  }
}
</script>

<template>
  <div class="relative min-h-dvh flex flex-col items-center justify-center bg-slate-50 dark:bg-canvas text-slate-900 dark:text-slate-100 font-sans antialiased transition-colors duration-200 px-4 py-16 sm:py-12 overflow-x-hidden">
    <!-- Subtle single brand radial ambient glow -->
    <div
      aria-hidden="true"
      class="pointer-events-none fixed inset-0 bg-[radial-gradient(640px_420px_at_50%_42%,rgba(124,58,237,0.10),transparent_72%)] dark:bg-[radial-gradient(640px_420px_at_50%_42%,rgba(124,58,237,0.15),transparent_72%)]"
    />

    <!-- Floating locale & theme controls -->
    <div class="absolute top-4 right-4 sm:top-6 sm:right-7 z-10 flex items-center gap-2">
      <LocaleSelector />
      <ThemeToggle />
    </div>

    <!-- Centered authentication shell -->
    <main class="relative z-10 w-full max-w-[420px] flex flex-col items-center gap-4 sm:gap-5">
      <section
        :class="[
          'w-full rounded-2xl border border-slate-200 dark:border-white/[0.08] bg-white dark:bg-canvas-subtle shadow-xl shadow-slate-900/5 dark:shadow-black/45 flex flex-col transition-colors',
          isRegisterBase ? 'p-6 sm:px-8 sm:py-7 gap-4 sm:gap-5' : 'p-6 sm:p-8 gap-5 sm:gap-6'
        ]"
      >
        <!-- Brand mark & heading -->
        <div class="flex flex-col items-center gap-3.5 text-center">
          <AppLogo size="lg" id-prefix="login-logo" />
          <div class="space-y-1.5">
            <h1 class="text-2xl font-bold tracking-tight text-slate-900 dark:text-slate-50 leading-tight">
              {{ formTitle }}
            </h1>
            <p class="text-sm sm:text-base text-slate-500 dark:text-slate-400 leading-normal [text-wrap:balance]">
              {{ formSubtitle }}
            </p>
          </div>
        </div>

        <!-- Google OAuth button & divider (login & register when configured) -->
        <template v-if="showGoogleAuth">
          <button
            type="button"
            data-testid="google-signin-btn"
            :disabled="isLoading"
            class="w-full h-11 px-4 rounded-xl border border-slate-200 dark:border-white/[0.08] bg-slate-100 hover:bg-slate-200/80 dark:bg-canvas-elevated dark:hover:bg-white/[0.08] text-slate-900 dark:text-slate-100 text-sm font-medium flex items-center justify-center gap-2.5 transition-colors cursor-pointer disabled:opacity-50 disabled:cursor-not-allowed whitespace-nowrap shrink-0"
            @click="triggerGoogleSignIn"
          >
            <svg class="w-[18px] h-[18px] shrink-0" viewBox="0 0 24 24" aria-hidden="true">
              <path d="M23.745 12.27c0-.7-.06-1.4-.19-2.07H12v4.51h6.6c-.29 1.52-1.14 2.82-2.4 3.68v3.05h3.88c2.27-2.09 3.665-5.17 3.665-9.17z" fill="#4285F4" />
              <path d="M12 24c3.24 0 5.95-1.08 7.93-2.91l-3.88-3.05c-1.08.72-2.45 1.16-4.05 1.16-3.12 0-5.77-2.1-6.72-4.93H1.25v3.15C3.26 21.36 7.33 24 12 24z" fill="#34A853" />
              <path d="M5.28 14.27c-.25-.72-.38-1.49-.38-2.27s.13-1.55.38-2.27V6.58H1.25C.45 8.18 0 9.99 0 12s.45 3.82 1.25 5.42l4.03-3.15z" fill="#FBBC05" />
              <path d="M12 4.75c1.77 0 3.35.61 4.6 1.8l3.42-3.42C17.95 1.19 15.24 0 12 0 7.33 0 3.26 2.64 1.25 6.58l4.03 3.15c.95-2.83 3.6-4.98 6.72-4.98z" fill="#EA4335" />
            </svg>
            <span>{{ $t('auth.google_sign_in_with') }}</span>
          </button>

          <div class="flex items-center gap-3 text-xs font-medium text-slate-400 dark:text-slate-500">
            <div class="flex-1 h-px bg-slate-200 dark:bg-white/[0.08]" aria-hidden="true" />
            <span class="whitespace-nowrap shrink-0">{{ $t('auth.or_continue_with') }}</span>
            <div class="flex-1 h-px bg-slate-200 dark:bg-white/[0.08]" aria-hidden="true" />
          </div>
        </template>

        <!-- Accessible error alert -->
        <div
          v-if="errorMessage"
          role="alert"
          class="p-3 rounded-xl bg-rose-500/10 border border-rose-500/20 text-rose-700 dark:text-rose-300 text-sm flex items-start gap-2.5"
        >
          <AlertCircle class="w-4 h-4 text-rose-500 shrink-0 mt-0.5" :stroke-width="1.75" aria-hidden="true" />
          <span class="flex-1 leading-snug">{{ errorMessage }}</span>
        </div>

        <!-- Auth form -->
        <form :class="isRegisterBase ? 'space-y-3' : 'space-y-4'" @submit.prevent="handleSubmit">
          <!-- OTP verification sub-step (register verify / password reset) -->
          <template v-if="otpStep">
            <div class="space-y-1.5">
              <label for="otpCode" class="block text-sm font-medium text-slate-700 dark:text-slate-300">
                {{ $t('auth.otp_code_label') }}
              </label>
              <input
                id="otpCode"
                v-model="otpCode"
                required
                inputmode="numeric"
                autocomplete="one-time-code"
                maxlength="6"
                :placeholder="$t('auth.otp_code_placeholder')"
                :class="[
                  'w-full h-12 px-4 rounded-xl border border-slate-200 dark:border-white/[0.08] bg-slate-50 dark:bg-canvas text-slate-900 dark:text-slate-50 placeholder-slate-400 dark:placeholder-slate-500 font-mono text-xl font-semibold text-center tabular-nums tracking-[0.4em] placeholder:font-sans placeholder:text-sm placeholder:font-normal placeholder:tracking-normal focus:border-brand-500 focus:ring-2 focus:ring-brand-500/20 transition-colors',
                  otpCode ? 'pl-[calc(1rem+0.4em)]' : ''
                ]"
              />
            </div>

            <template v-if="authMode === 'forgot-password'">
              <div class="space-y-1.5">
                <label for="newPassword" class="block text-sm font-medium text-slate-700 dark:text-slate-300">
                  {{ $t('auth.otp_new_password_label') }}
                </label>
                <div class="relative">
                  <input
                    id="newPassword"
                    v-model="password"
                    required
                    :type="showPassword ? 'text' : 'password'"
                    minlength="8"
                    autocomplete="new-password"
                    :placeholder="$t('auth.password_placeholder')"
                    class="w-full h-11 pl-3.5 pr-11 rounded-xl border border-slate-200 dark:border-white/[0.08] bg-slate-50 dark:bg-canvas text-slate-900 dark:text-slate-50 placeholder-slate-400 dark:placeholder-slate-500 text-sm sm:text-base focus:border-brand-500 focus:ring-2 focus:ring-brand-500/20 transition-colors"
                  />
                  <button
                    type="button"
                    class="absolute right-2 top-1/2 -translate-y-1/2 p-1.5 rounded-md text-slate-400 hover:text-slate-600 dark:hover:text-slate-200 focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-500 transition cursor-pointer"
                    :aria-label="showPassword ? 'Hide password' : 'Show password'"
                    @click="showPassword = !showPassword"
                  >
                    <EyeOff v-if="showPassword" class="w-4 h-4" :stroke-width="1.75" aria-hidden="true" />
                    <Eye v-else class="w-4 h-4" :stroke-width="1.75" aria-hidden="true" />
                  </button>
                </div>
              </div>

              <div class="space-y-1.5">
                <label for="confirmNewPassword" class="block text-sm font-medium text-slate-700 dark:text-slate-300">
                  {{ $t('auth.otp_confirm_password_label') }}
                </label>
                <div class="relative">
                  <input
                    id="confirmNewPassword"
                    v-model="confirmPassword"
                    required
                    :type="showConfirmPassword ? 'text' : 'password'"
                    minlength="8"
                    autocomplete="new-password"
                    :placeholder="$t('auth.confirm_password_placeholder')"
                    class="w-full h-11 pl-3.5 pr-11 rounded-xl border border-slate-200 dark:border-white/[0.08] bg-slate-50 dark:bg-canvas text-slate-900 dark:text-slate-50 placeholder-slate-400 dark:placeholder-slate-500 text-sm sm:text-base focus:border-brand-500 focus:ring-2 focus:ring-brand-500/20 transition-colors"
                  />
                  <button
                    type="button"
                    class="absolute right-2 top-1/2 -translate-y-1/2 p-1.5 rounded-md text-slate-400 hover:text-slate-600 dark:hover:text-slate-200 focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-500 transition cursor-pointer"
                    :aria-label="showConfirmPassword ? 'Hide password' : 'Show password'"
                    @click="showConfirmPassword = !showConfirmPassword"
                  >
                    <EyeOff v-if="showConfirmPassword" class="w-4 h-4" :stroke-width="1.75" aria-hidden="true" />
                    <Eye v-else class="w-4 h-4" :stroke-width="1.75" aria-hidden="true" />
                  </button>
                </div>
                <p
                  v-if="confirmPassword && confirmPassword !== password"
                  class="text-xs text-rose-500 font-medium flex items-center gap-1.5 pt-0.5"
                >
                  <AlertCircle class="w-3.5 h-3.5 shrink-0" aria-hidden="true" />
                  <span>{{ $t('auth.passwords_mismatch') }}</span>
                </p>
              </div>
            </template>

            <div class="flex items-center justify-between gap-3 text-sm">
              <span class="text-slate-500 dark:text-slate-400 whitespace-nowrap shrink-0">
                {{ $t('auth.otp_no_code') }}
              </span>
              <button
                type="button"
                :disabled="resendCooldown > 0 || isLoading"
                class="font-medium text-brand-600 dark:text-brand-300 hover:text-brand-500 transition-colors cursor-pointer disabled:opacity-50 disabled:cursor-not-allowed whitespace-nowrap shrink-0"
                @click="handleResend"
              >
                <span v-if="resendCooldown > 0">{{ $t('auth.otp_resend_in', { seconds: resendCooldown }) }}</span>
                <span v-else>{{ $t('auth.otp_resend') }}</span>
              </button>
            </div>
          </template>

          <!-- Standard auth fields -->
          <template v-else>
            <div v-if="authMode === 'register'" class="space-y-1.5">
              <label for="name" class="block text-sm font-medium text-slate-700 dark:text-slate-300">
                {{ $t('auth.name_label') }}
              </label>
              <input
                id="name"
                v-model="name"
                required
                type="text"
                autocomplete="name"
                :placeholder="$t('auth.name_placeholder')"
                class="w-full h-11 px-3.5 rounded-xl border border-slate-200 dark:border-white/[0.08] bg-slate-50 dark:bg-canvas text-slate-900 dark:text-slate-50 placeholder-slate-400 dark:placeholder-slate-500 text-sm sm:text-base focus:border-brand-500 focus:ring-2 focus:ring-brand-500/20 transition-colors"
              />
            </div>

            <div class="space-y-1.5">
              <label for="email" class="block text-sm font-medium text-slate-700 dark:text-slate-300">
                {{ $t('auth.email_label') }}
              </label>
              <input
                id="email"
                v-model="email"
                required
                type="email"
                autocomplete="email"
                :placeholder="$t('auth.email_placeholder')"
                class="w-full h-11 px-3.5 rounded-xl border border-slate-200 dark:border-white/[0.08] bg-slate-50 dark:bg-canvas text-slate-900 dark:text-slate-50 placeholder-slate-400 dark:placeholder-slate-500 text-sm sm:text-base focus:border-brand-500 focus:ring-2 focus:ring-brand-500/20 transition-colors"
              />
            </div>

            <div v-if="authMode !== 'forgot-password'" class="space-y-1.5">
              <div class="flex items-center justify-between gap-2">
                <label for="password" class="block text-sm font-medium text-slate-700 dark:text-slate-300">
                  {{ $t('auth.password_label') }}
                </label>
                <button
                  v-if="authMode === 'login'"
                  type="button"
                  data-testid="forgot-password-link"
                  class="text-sm font-medium text-brand-600 dark:text-brand-300 hover:text-brand-500 transition-colors cursor-pointer whitespace-nowrap shrink-0"
                  @click="setAuthMode('forgot-password')"
                >
                  {{ $t('auth.forgot_password_link') }}
                </button>
              </div>
              <div class="relative">
                <input
                  id="password"
                  v-model="password"
                  required
                  :type="showPassword ? 'text' : 'password'"
                  minlength="8"
                  :autocomplete="authMode === 'register' ? 'new-password' : 'current-password'"
                  :placeholder="authMode === 'register' ? $t('auth.password_placeholder') : $t('auth.password_entry_placeholder')"
                  class="w-full h-11 pl-3.5 pr-11 rounded-xl border border-slate-200 dark:border-white/[0.08] bg-slate-50 dark:bg-canvas text-slate-900 dark:text-slate-50 placeholder-slate-400 dark:placeholder-slate-500 text-sm sm:text-base focus:border-brand-500 focus:ring-2 focus:ring-brand-500/20 transition-colors"
                />
                <button
                  type="button"
                  class="absolute right-2 top-1/2 -translate-y-1/2 p-1.5 rounded-md text-slate-400 hover:text-slate-600 dark:hover:text-slate-200 focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-500 transition cursor-pointer"
                  :aria-label="showPassword ? 'Hide password' : 'Show password'"
                  @click="showPassword = !showPassword"
                >
                  <EyeOff v-if="showPassword" class="w-4 h-4" :stroke-width="1.75" aria-hidden="true" />
                  <Eye v-else class="w-4 h-4" :stroke-width="1.75" aria-hidden="true" />
                </button>
              </div>
            </div>

            <div v-if="authMode === 'register'" class="space-y-1.5">
              <label for="confirmPassword" class="block text-sm font-medium text-slate-700 dark:text-slate-300">
                {{ $t('auth.confirm_password_label') }}
              </label>
              <div class="relative">
                <input
                  id="confirmPassword"
                  v-model="confirmPassword"
                  required
                  :type="showConfirmPassword ? 'text' : 'password'"
                  minlength="8"
                  autocomplete="new-password"
                  :placeholder="$t('auth.confirm_password_placeholder')"
                  class="w-full h-11 pl-3.5 pr-11 rounded-xl border border-slate-200 dark:border-white/[0.08] bg-slate-50 dark:bg-canvas text-slate-900 dark:text-slate-50 placeholder-slate-400 dark:placeholder-slate-500 text-sm sm:text-base focus:border-brand-500 focus:ring-2 focus:ring-brand-500/20 transition-colors"
                />
                <button
                  type="button"
                  class="absolute right-2 top-1/2 -translate-y-1/2 p-1.5 rounded-md text-slate-400 hover:text-slate-600 dark:hover:text-slate-200 focus:outline-none focus-visible:ring-2 focus-visible:ring-brand-500 transition cursor-pointer"
                  :aria-label="showConfirmPassword ? 'Hide password' : 'Show password'"
                  @click="showConfirmPassword = !showConfirmPassword"
                >
                  <EyeOff v-if="showConfirmPassword" class="w-4 h-4" :stroke-width="1.75" aria-hidden="true" />
                  <Eye v-else class="w-4 h-4" :stroke-width="1.75" aria-hidden="true" />
                </button>
              </div>
              <p
                v-if="confirmPassword && confirmPassword !== password"
                class="text-xs text-rose-500 font-medium flex items-center gap-1.5 pt-0.5"
              >
                <AlertCircle class="w-3.5 h-3.5 shrink-0" aria-hidden="true" />
                <span>{{ $t('auth.passwords_mismatch') }}</span>
              </p>
            </div>

            <div v-if="authMode === 'login'" class="flex items-center pt-0.5">
              <label class="inline-flex items-center gap-2 cursor-pointer text-sm text-slate-600 dark:text-slate-400 select-none">
                <input
                  v-model="rememberSession"
                  name="rememberMe"
                  type="checkbox"
                  class="w-4 h-4 rounded border-slate-300 dark:border-white/20 accent-brand-600 cursor-pointer"
                />
                <span>{{ $t('auth.remember_session') }}</span>
              </label>
            </div>
          </template>

          <!-- Primary submit button -->
          <div class="pt-1">
            <button
              type="submit"
              :disabled="isLoading"
              class="w-full h-11 px-4 rounded-xl bg-brand-600 hover:bg-brand-500 active:scale-[0.99] text-white font-semibold text-sm sm:text-base shadow-sm shadow-brand-600/25 transition-all flex items-center justify-center gap-2 cursor-pointer disabled:opacity-60 disabled:cursor-not-allowed whitespace-nowrap shrink-0"
            >
              <span v-if="isLoading" class="w-4 h-4 border-2 border-white/30 border-t-white rounded-full animate-spin" aria-hidden="true" />
              <span>{{ submitLabel }}</span>
            </button>
          </div>
        </form>

        <!-- Back action for forgot-password / OTP sub-step -->
        <button
          v-if="otpStep || authMode === 'forgot-password'"
          type="button"
          data-testid="auth-back-btn"
          class="inline-flex items-center justify-center gap-1.5 text-sm font-medium text-slate-500 hover:text-slate-800 dark:text-slate-400 dark:hover:text-slate-100 transition-colors cursor-pointer py-0.5 whitespace-nowrap shrink-0"
          @click="otpStep ? cancelOtpStep() : setAuthMode('login')"
        >
          <ArrowLeft class="w-4 h-4" :stroke-width="1.75" aria-hidden="true" />
          <span>{{ otpStep ? $t('auth.otp_back') : $t('auth.back_to_signin_btn') }}</span>
        </button>

        <!-- Link-based switch between login & register -->
        <p v-else class="text-center text-sm text-slate-500 dark:text-slate-400">
          <span>{{ authMode === 'login' ? $t('auth.dont_have_account') : $t('auth.already_have_account') }}</span>
          <button
            type="button"
            data-testid="auth-mode-switch"
            class="ml-1 font-semibold text-brand-600 dark:text-brand-300 hover:text-brand-500 transition-colors cursor-pointer whitespace-nowrap shrink-0"
            @click="setAuthMode(authMode === 'login' ? 'register' : 'login')"
          >
            {{ authMode === 'login' ? $t('auth.sign_up_link') : $t('auth.sign_in_link') }}
          </button>
        </p>
      </section>

      <!-- Balanced plain-text legal notice -->
      <p class="text-xs text-slate-500 dark:text-slate-400 text-center leading-relaxed px-2 [text-wrap:balance]">
        {{ $t('auth.terms_agreement') }}
      </p>
    </main>
  </div>
</template>

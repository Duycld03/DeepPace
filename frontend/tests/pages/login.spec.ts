import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest'
import type { Mock } from 'vitest'
import { mount, flushPromises } from '@vue/test-utils'
import { setActivePinia, createPinia } from 'pinia'
import LoginPage from '~/pages/login.vue'
import App from '~/app.vue'
import { useAuthStore } from '~/stores/useAuthStore'

interface GoogleAccountsIdMock {
  initialize: Mock
  renderButton?: Mock
  prompt?: Mock
}

interface GoogleAccountsOauth2Mock {
  initTokenClient?: Mock
}

interface WindowWithGoogle extends Window {
  google?: {
    accounts?: {
      oauth2?: GoogleAccountsOauth2Mock
      id?: GoogleAccountsIdMock
    }
  }
}

interface MockPublicConfig {
  apiBaseUrl: string
  googleClientId: string
}

interface GlobalWithRuntimeConfig {
  useRuntimeConfig: () => {
    public: MockPublicConfig
  }
  navigateTo: Mock
}

interface GlobalWithRoute {
  useRoute: () => {
    path: string
    params: Record<string, string>
    query: Record<string, string>
  }
}

const defaultStubs = {
  NuxtLink: { template: '<a><slot /></a>' },
  LocaleSelector: { template: '<div data-testid="locale-selector">Locale</div>' },
  ThemeToggle: { template: '<div data-testid="theme-toggle">Theme</div>' }
}

function mountLogin(stubs: Record<string, unknown> = defaultStubs) {
  return mount(LoginPage, {
    global: { stubs }
  })
}

describe('pages/login.vue', () => {
  const win = window as unknown as WindowWithGoogle
  const globalObj = globalThis as unknown as GlobalWithRuntimeConfig
  const globalRoute = globalThis as unknown as GlobalWithRoute
  let originalGoogle: unknown

  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    originalGoogle = win.google
    globalObj.useRuntimeConfig().public.googleClientId = 'mock-google-client-id'
  })

  afterEach(() => {
    win.google = originalGoogle as WindowWithGoogle['google']
    globalObj.useRuntimeConfig().public.googleClientId = 'mock-google-client-id'
  })

  it('renders sign-in form with email, password, remember-me checkbox, and floating controls', () => {
    const wrapper = mountLogin()

    expect(wrapper.find('#email').exists()).toBe(true)
    expect(wrapper.find('#password').exists()).toBe(true)
    expect(wrapper.find('input[name="rememberMe"]').exists()).toBe(true)
    expect((wrapper.find('input[name="rememberMe"]').element as HTMLInputElement).checked).toBe(true)
    expect(wrapper.find('[data-testid="locale-selector"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="theme-toggle"]').exists()).toBe(true)
    expect(wrapper.find('svg[aria-label="DeepPace"]').exists()).toBe(true)
    expect(wrapper.find('header').exists()).toBe(false)
    expect(wrapper.find('footer').exists()).toBe(false)
    expect(wrapper.text()).not.toContain('↵ RETURN')
    expect(wrapper.text()).not.toContain('auth.recovery_tab_title')
    expect(wrapper.text()).not.toContain('auth.zero_knowledge_badge')
    expect(wrapper.text()).not.toContain('auth.oauth_bypass_notice')
  })

  it('hides Google button and divider and skips GSI init when googleClientId is missing', async () => {
    globalObj.useRuntimeConfig().public.googleClientId = ''

    const initializeSpy = vi.fn()
    const initTokenClientSpy = vi.fn()
    win.google = {
      accounts: {
        oauth2: { initTokenClient: initTokenClientSpy },
        id: { initialize: initializeSpy }
      }
    }
    const consoleWarnSpy = vi.spyOn(console, 'warn').mockImplementation(() => {})

    const wrapper = mountLogin()

    expect(wrapper.find('[data-testid="google-signin-btn"]').exists()).toBe(false)
    expect(wrapper.text()).not.toContain('auth.or_continue_with')

    await vi.waitFor(() => {
      expect(consoleWarnSpy).toHaveBeenCalledWith(
        '[DeepPace Auth] Google Client ID is not configured. Google Sign-In is disabled.'
      )
    }, { timeout: 1000 })

    expect(initializeSpy).not.toHaveBeenCalled()
    expect(initTokenClientSpy).not.toHaveBeenCalled()
  })

  it('shows Google Sign-In button in both login and register modes when googleClientId is configured', async () => {
    globalObj.useRuntimeConfig().public.googleClientId = 'test-google-client-id.apps.googleusercontent.com'

    const initTokenClientSpy = vi.fn()
    const initializeSpy = vi.fn()
    win.google = {
      accounts: {
        oauth2: { initTokenClient: initTokenClientSpy },
        id: { initialize: initializeSpy }
      }
    }

    const wrapper = mount(LoginPage, {
      attachTo: document.body,
      global: { stubs: defaultStubs }
    })

    await vi.waitFor(() => {
      expect(initTokenClientSpy).toHaveBeenCalledWith(
        expect.objectContaining({
          client_id: 'test-google-client-id.apps.googleusercontent.com'
        })
      )
    }, { timeout: 1000 })

    expect(wrapper.find('[data-testid="google-signin-btn"]').exists()).toBe(true)
    expect(wrapper.text()).toContain('auth.or_continue_with')

    await wrapper.find('[data-testid="auth-mode-switch"]').trigger('click')
    expect(wrapper.find('[data-testid="google-signin-btn"]').exists()).toBe(true)
    expect(wrapper.text()).toContain('auth.or_continue_with')

    wrapper.unmount()
  })

  it('redirects to /today when user is already logged in on mount', async () => {
    const authStore = useAuthStore()
    const token = `e30.${btoa(JSON.stringify({ sub: 'u1', exp: Math.floor(Date.now() / 1000) + 3600 }))}.signature`
    await authStore.setSession(token, { id: 'u1', email: 'test@example.com', name: 'Tester', preferredLocale: 'en' })

    mountLogin()
    await flushPromises()

    expect(globalObj.navigateTo).toHaveBeenCalledWith('/today')
  })

  it('switches between login and register via bottom link while preserving email', async () => {
    const wrapper = mountLogin()

    await wrapper.find('#email').setValue('learner@deeppace.dev')
    await wrapper.find('[data-testid="auth-mode-switch"]').trigger('click')

    expect(wrapper.find('#name').exists()).toBe(true)
    expect((wrapper.find('#email').element as HTMLInputElement).value).toBe('learner@deeppace.dev')
    expect(wrapper.find('#password').exists()).toBe(true)
    expect(wrapper.find('#confirmPassword').exists()).toBe(true)
    expect(wrapper.find('[data-testid="forgot-password-link"]').exists()).toBe(false)
    expect(wrapper.find('input[name="rememberMe"]').exists()).toBe(false)

    await wrapper.find('[data-testid="auth-mode-switch"]').trigger('click')
    expect(wrapper.find('#name').exists()).toBe(false)
    expect((wrapper.find('#email').element as HTMLInputElement).value).toBe('learner@deeppace.dev')
    expect(wrapper.find('[data-testid="forgot-password-link"]').exists()).toBe(true)
  })

  it('shows password mismatch warning when confirm password does not match', async () => {
    const wrapper = mountLogin()

    await wrapper.find('[data-testid="auth-mode-switch"]').trigger('click')
    await wrapper.find('#password').setValue('Password123!')
    await wrapper.find('#confirmPassword').setValue('DifferentPassword!')

    expect(wrapper.text()).toContain('passwords_mismatch')
  })

  it('toggles password visibility and updates aria-label', async () => {
    const wrapper = mountLogin()

    expect(wrapper.find('#password').attributes('type')).toBe('password')
    const eyeToggle = wrapper.find('button[aria-label="Show password"]')
    expect(eyeToggle.exists()).toBe(true)

    await eyeToggle.trigger('click')
    expect(wrapper.find('#password').attributes('type')).toBe('text')
    expect(wrapper.find('button[aria-label="Hide password"]').exists()).toBe(true)
  })

  it('submits login credentials including rememberMe state', async () => {
    const authStore = useAuthStore()
    const loginSpy = vi.spyOn(authStore, 'login').mockResolvedValue({
      token: 'mock-token',
      user: { id: 'u1', email: 'user@example.com', name: 'User', preferredLocale: 'en' }
    })

    const wrapper = mountLogin()
    await wrapper.find('#email').setValue('user@example.com')
    await wrapper.find('#password').setValue('password123')
    await wrapper.find('input[name="rememberMe"]').setValue(false)
    await wrapper.find('form').trigger('submit.prevent')

    expect(loginSpy).toHaveBeenCalledWith('user@example.com', 'password123', false)
  })

  it('submits register request (step 1), advances to OTP step, and hides Google button', async () => {
    const authStore = useAuthStore()
    const registerSpy = vi.spyOn(authStore, 'registerRequest').mockResolvedValue({ email: 'alex@example.com' })

    const wrapper = mountLogin()
    await wrapper.find('[data-testid="auth-mode-switch"]').trigger('click')

    await wrapper.find('#name').setValue('Alex Morgan')
    await wrapper.find('#email').setValue('alex@example.com')
    await wrapper.find('#password').setValue('SecurePass123!')
    await wrapper.find('#confirmPassword').setValue('SecurePass123!')

    await wrapper.find('form').trigger('submit.prevent')
    await flushPromises()

    expect(registerSpy).toHaveBeenCalledWith('alex@example.com', 'SecurePass123!', 'Alex Morgan', 'en')
    expect(wrapper.find('#otpCode').exists()).toBe(true)
    expect(wrapper.find('#otpCode').attributes('inputmode')).toBe('numeric')
    expect(wrapper.find('#otpCode').attributes('autocomplete')).toBe('one-time-code')
    expect(wrapper.find('[data-testid="google-signin-btn"]').exists()).toBe(false)
  })

  it('validates required fields before submitting register', async () => {
    const authStore = useAuthStore()
    const registerSpy = vi.spyOn(authStore, 'registerRequest').mockResolvedValue({ email: 'alex@example.com' })
    const wrapper = mountLogin()

    await wrapper.find('[data-testid="auth-mode-switch"]').trigger('click')

    await wrapper.find('form').trigger('submit.prevent')
    expect(registerSpy).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('auth.toast_enter_credentials')

    await wrapper.find('#email').setValue('alex@example.com')
    await wrapper.find('#password').setValue('SecurePass123!')
    await wrapper.find('#confirmPassword').setValue('SecurePass123!')
    await wrapper.find('form').trigger('submit.prevent')
    expect(registerSpy).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('auth.toast_name_required')

    await wrapper.find('#name').setValue('Alex Morgan')
    await wrapper.find('#password').setValue('short')
    await wrapper.find('#confirmPassword').setValue('short')
    await wrapper.find('form').trigger('submit.prevent')
    expect(registerSpy).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('api_errors.AUTH_PASSWORD_TOO_SHORT')
  })

  it('runs the two-step forgot-password OTP flow without advisory banner and returns to sign-in', async () => {
    const authStore = useAuthStore()
    const forgotSpy = vi.spyOn(authStore, 'forgotPassword').mockResolvedValue({ message: 'ok' })
    const resetSpy = vi.spyOn(authStore, 'resetPassword').mockResolvedValue({ message: 'ok' })

    const wrapper = mountLogin()

    await wrapper.find('[data-testid="forgot-password-link"]').trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('auth.recover_cockpit_title')
    expect(wrapper.text()).not.toContain('auth.oauth_bypass_notice')
    expect(wrapper.find('[data-testid="google-signin-btn"]').exists()).toBe(false)

    await wrapper.find('#email').setValue('developer@deeppace.test')
    await wrapper.find('form').trigger('submit.prevent')
    await flushPromises()

    expect(forgotSpy).toHaveBeenCalledWith('developer@deeppace.test')
    expect(wrapper.find('#otpCode').exists()).toBe(true)
    expect(wrapper.find('#newPassword').exists()).toBe(true)
    expect(wrapper.find('#confirmNewPassword').exists()).toBe(true)

    await wrapper.find('#otpCode').setValue('123456')
    await wrapper.find('#newPassword').setValue('brandnew123')
    await wrapper.find('#confirmNewPassword').setValue('brandnew123')
    await wrapper.find('form').trigger('submit.prevent')
    await flushPromises()

    expect(resetSpy).toHaveBeenCalledWith('developer@deeppace.test', '123456', 'brandnew123')
    expect(wrapper.text()).toContain('auth.welcome_title')
  })

  it('returns to login from forgot-password when clicking back button', async () => {
    const wrapper = mountLogin()

    await wrapper.find('[data-testid="forgot-password-link"]').trigger('click')
    expect(wrapper.text()).toContain('auth.recover_cockpit_title')

    await wrapper.find('[data-testid="auth-back-btn"]').trigger('click')
    expect(wrapper.text()).toContain('auth.welcome_title')
  })

  it('renders plain-text terms notice without dead hash links', () => {
    const wrapper = mountLogin()

    expect(wrapper.text()).toContain('auth.terms_agreement')
    expect(wrapper.findAll('a[href="#"]').length).toBe(0)
  })

  describe('app shell isolation', () => {
    it('suppresses AppHeader on /login route', () => {
      const origUseRoute = globalRoute.useRoute
      globalRoute.useRoute = () => ({ path: '/login', params: {}, query: {} })

      const wrapper = mount(App, {
        global: {
          stubs: {
            AppHeader: { template: '<header data-testid="header">Header</header>' },
            AppSidebar: true,
            AppCommandPalette: true,
            AppToastContainer: true,
            NuxtPage: true
          }
        }
      })

      expect(wrapper.find('[data-testid="header"]').exists()).toBe(false)
      globalRoute.useRoute = origUseRoute
    })

    it('suppresses AppSidebar on /login route', () => {
      const origUseRoute = globalRoute.useRoute
      globalRoute.useRoute = () => ({ path: '/login', params: {}, query: {} })

      const wrapper = mount(App, {
        global: {
          stubs: {
            AppHeader: true,
            AppSidebar: { template: '<aside data-testid="sidebar">Sidebar</aside>' },
            AppCommandPalette: true,
            AppToastContainer: true,
            NuxtPage: true
          }
        }
      })

      expect(wrapper.find('[data-testid="sidebar"]').exists()).toBe(false)
      globalRoute.useRoute = origUseRoute
    })

    it('renders AppHeader and AppSidebar on non-auth route', () => {
      const origUseRoute = globalRoute.useRoute
      globalRoute.useRoute = () => ({ path: '/today', params: {}, query: {} })

      const wrapper = mount(App, {
        global: {
          stubs: {
            AppHeader: { template: '<header data-testid="header">Header</header>' },
            AppSidebar: { template: '<aside data-testid="sidebar">Sidebar</aside>' },
            AppCommandPalette: true,
            AppToastContainer: true,
            NuxtPage: true
          }
        }
      })

      expect(wrapper.find('[data-testid="header"]').exists()).toBe(true)
      expect(wrapper.find('[data-testid="sidebar"]').exists()).toBe(true)
      globalRoute.useRoute = origUseRoute
    })
  })

  describe('Route-scoped Google Identity Services script loading', () => {
    const GSI_SRC = 'https://accounts.google.com/gsi/client'

    beforeEach(async () => {
      document.head.querySelectorAll(`script[src="${GSI_SRC}"]`).forEach(el => el.remove())
      delete win.google
      localStorage.clear()
      const useCookieFn = (globalThis as unknown as { useCookie: (name: string) => { value: string | null } }).useCookie
      useCookieFn('deeppace_token').value = null
      useCookieFn('refreshToken').value = null
      await useAuthStore().clearSession()
    })

    afterEach(() => {
      document.head.querySelectorAll(`script[src="${GSI_SRC}"]`).forEach(el => el.remove())
      delete win.google
    })

    it('dynamically injects one GSI script when googleClientId is set and initializes on load', async () => {
      const initTokenClientSpy = vi.fn()
      const initializeSpy = vi.fn()
      const wrapper = mountLogin()

      await flushPromises()
      const scripts = document.head.querySelectorAll<HTMLScriptElement>(`script[src="${GSI_SRC}"]`)
      expect(scripts).toHaveLength(1)
      expect(scripts[0]?.async).toBe(true)
      expect(scripts[0]?.defer).toBe(true)

      win.google = {
        accounts: {
          oauth2: { initTokenClient: initTokenClientSpy },
          id: { initialize: initializeSpy }
        }
      }
      scripts[0]?.dispatchEvent(new Event('load'))
      await flushPromises()

      expect(initTokenClientSpy).toHaveBeenCalledWith(
        expect.objectContaining({ client_id: 'mock-google-client-id' })
      )
      expect(initializeSpy).toHaveBeenCalledWith(
        expect.objectContaining({ client_id: 'mock-google-client-id' })
      )
      wrapper.unmount()
    })

    it('does not inject GSI script when googleClientId is empty', async () => {
      globalObj.useRuntimeConfig().public.googleClientId = ''
      const consoleWarnSpy = vi.spyOn(console, 'warn').mockImplementation(() => {})
      const wrapper = mountLogin()

      await flushPromises()
      expect(document.head.querySelectorAll(`script[src="${GSI_SRC}"]`)).toHaveLength(0)
      expect(consoleWarnSpy).toHaveBeenCalledWith(
        '[DeepPace Auth] Google Client ID is not configured. Google Sign-In is disabled.'
      )
      wrapper.unmount()
    })

    it('reuses existing GSI script tag across remounts without duplication', async () => {
      const first = mountLogin()
      await flushPromises()
      first.unmount()

      const second = mountLogin()
      await flushPromises()
      expect(document.head.querySelectorAll(`script[src="${GSI_SRC}"]`)).toHaveLength(1)
      second.unmount()
    })
  })
})

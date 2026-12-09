import type { AuthTokens, Role } from '~/types/api'

export function useAuth() {
  const store = useAuthStore()
  const config = useRuntimeConfig()
  const api = useApi()

  async function login(tenantSlug: string, email: string, password: string) {
    const t = await $fetch<AuthTokens>(`${config.public.apiBase}/auth/login`, { method: 'POST', body: { tenantSlug, email, password } })
    store.set(t)
  }
  async function logout() {
    try { await api('/auth/logout', { method: 'POST', body: { refreshToken: store.tokens?.refreshToken }, silent: true }) } catch { /* ignore */ }
    store.clear()
    await navigateTo('/login')
  }
  const can = (...roles: Role[]) => !!store.role && roles.includes(store.role)
  return { login, logout, can, isAuthenticated: computed(() => store.isAuthenticated), role: computed(() => store.role) }
}

import type { AuthTokens, Problem } from '~/types/api'

export class ApiError extends Error {
  constructor(public problem: Problem | null, public status: number) { super(problem?.detail || 'Erro') }
}

/** Typed fetch: bearer token, idempotency key on POST, single transparent refresh on 401, global error toast. */
export default defineNuxtPlugin(() => {
  const config = useRuntimeConfig()
  const auth = useAuthStore()
  const ui = useUiStore()
  auth.load()
  let refreshing: Promise<void> | null = null

  async function refresh() {
    const res = await $fetch<AuthTokens>(`${config.public.apiBase}/auth/refresh`, { method: 'POST', body: { refreshToken: auth.tokens?.refreshToken } })
    auth.set(res)
  }

  async function api<T>(path: string, opts: { method?: string; body?: unknown; retry?: boolean; silent?: boolean } = {}): Promise<T> {
    const { method = 'GET', body, retry = true, silent = false } = opts
    const headers: Record<string, string> = {}
    if (auth.tokens) headers.Authorization = `Bearer ${auth.tokens.accessToken}`
    if (method === 'POST') headers['Idempotency-Key'] = crypto.randomUUID()
    try {
      return await $fetch<T>(`${config.public.apiBase}${path}`, { method: method as 'GET', body: body as Record<string, unknown>, headers })
    } catch (e: unknown) {
      const err = e as { status?: number; data?: Problem }
      if (err.status === 401 && retry && auth.tokens?.refreshToken) {
        refreshing ??= refresh().finally(() => { refreshing = null })
        try { await refreshing } catch { auth.clear(); await navigateTo('/login'); throw new ApiError(null, 401) }
        return api<T>(path, { ...opts, retry: false })
      }
      const apiErr = new ApiError(err.data ?? null, err.status ?? 0)
      if (!silent) ui.notify(apiErr.message, true)
      throw apiErr
    }
  }

  return { provide: { api } }
})

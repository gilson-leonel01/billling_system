import { defineStore } from 'pinia'
import type { AuthTokens, Role } from '~/types/api'

const KEY = 'billing.session'

export const useAuthStore = defineStore('auth', {
  state: () => ({ tokens: null as AuthTokens | null }),
  getters: {
    isAuthenticated: (s) => !!s.tokens?.accessToken,
    role: (s): Role | null => s.tokens?.role ?? null,
  },
  actions: {
    load() {
      if (import.meta.client) {
        try { this.tokens = JSON.parse(sessionStorage.getItem(KEY) || 'null') } catch { this.tokens = null }
      }
    },
    set(t: AuthTokens) { this.tokens = t; sessionStorage.setItem(KEY, JSON.stringify(t)) },
    clear() { this.tokens = null; sessionStorage.removeItem(KEY) },
  },
})

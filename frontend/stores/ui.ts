import { defineStore } from 'pinia'
export const useUiStore = defineStore('ui', {
  state: () => ({ toast: null as { message: string; error: boolean } | null }),
  actions: {
    notify(message: string, error = false) {
      this.toast = { message, error }
      setTimeout(() => { this.toast = null }, 3500)
    },
  },
})

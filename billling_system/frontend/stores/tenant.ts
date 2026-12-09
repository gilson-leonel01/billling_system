import { defineStore } from 'pinia'
export const useTenantStore = defineStore('tenant', {
  state: () => ({ id: '', name: '', slug: '', currency: 'AOA' }),
})

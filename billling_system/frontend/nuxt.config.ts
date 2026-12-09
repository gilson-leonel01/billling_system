export default defineNuxtConfig({
  compatibilityDate: '2024-10-01',
  ssr: false,
  modules: ['@pinia/nuxt', '@nuxt/eslint'],
  css: ['~/assets/css/main.css'],
  runtimeConfig: { public: { apiBase: 'http://localhost:5001/api/v1' } },
  typescript: { strict: true },
  app: { head: { title: 'Billing', htmlAttrs: { lang: 'pt' } } },
})

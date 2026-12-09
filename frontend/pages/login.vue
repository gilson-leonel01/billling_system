<script setup lang="ts">
definePageMeta({ layout: 'auth' })
const { login } = useAuth()
const ui = useUiStore()
const f = reactive({ tenantSlug: '', email: '', password: '' })
const busy = ref(false)
async function submit() {
  if (!f.tenantSlug || !f.email || !f.password) return ui.notify('Preencha todos os campos', true)
  busy.value = true
  try { await login(f.tenantSlug, f.email, f.password); await navigateTo('/dashboard') }
  catch (e: unknown) { ui.notify((e as { data?: { detail?: string } }).data?.detail || 'Falha no login', true) }
  finally { busy.value = false }
}
</script>
<template>
  <form class="card" style="width:min(420px,92vw)" @submit.prevent="submit">
    <h2>Entrar</h2>
    <label>Empresa (slug)</label><input v-model="f.tenantSlug">
    <label style="margin-top:.8rem">Email</label><input v-model="f.email" type="email">
    <label style="margin-top:.8rem">Password</label><input v-model="f.password" type="password">
    <button type="submit" :disabled="busy" style="margin-top:1rem;width:100%">Entrar</button>
  </form>
</template>

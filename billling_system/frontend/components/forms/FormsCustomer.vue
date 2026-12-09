<script setup lang="ts">
import type { CreateCustomer } from '~/types/api'
const emit = defineEmits<{ saved: [] }>()
const api = useApi()
const ui = useUiStore()
const form = reactive<CreateCustomer>({ name: '', taxId: '', email: '', phone: '', address: { line1: '', line2: '', city: '', country: 'AO' } })
const errors = reactive<Record<string, string>>({})
const busy = ref(false)

function validate() {
  for (const k of Object.keys(errors)) delete errors[k]
  if (!form.name.trim()) errors.name = 'Obrigatório'
  if (!/^[A-Za-z0-9]{6,20}$/.test(form.taxId.trim())) errors.taxId = 'NIF inválido (6–20 letras/números)'
  if (form.email && !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(form.email)) errors.email = 'Email inválido'
  if (!form.address.line1.trim()) errors.line1 = 'Obrigatório'
  if (!form.address.city.trim()) errors.city = 'Obrigatório'
  return Object.keys(errors).length === 0
}

async function submit() {
  if (!validate()) return
  busy.value = true
  try {
    await api('/customers', { method: 'POST', body: form })
    ui.notify('Cliente criado')
    emit('saved')
  } catch { /* toast already shown */ } finally { busy.value = false }
}
</script>
<template>
  <form novalidate @submit.prevent="submit">
    <div class="grid2">
      <div><label>Nome</label><input v-model="form.name"><div class="error">{{ errors.name }}</div></div>
      <div><label>NIF</label><input v-model="form.taxId"><div class="error">{{ errors.taxId }}</div></div>
      <div><label>Email</label><input v-model="form.email" type="email"><div class="error">{{ errors.email }}</div></div>
      <div><label>Telefone</label><input v-model="form.phone"></div>
      <div><label>Morada</label><input v-model="form.address.line1"><div class="error">{{ errors.line1 }}</div></div>
      <div><label>Cidade</label><input v-model="form.address.city"><div class="error">{{ errors.city }}</div></div>
      <div><label>País</label><input v-model="form.address.country"></div>
    </div>
    <button type="submit" :disabled="busy" style="margin-top:1rem">Guardar</button>
  </form>
</template>

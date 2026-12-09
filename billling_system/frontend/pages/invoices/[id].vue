<script setup lang="ts">
import type { Invoice } from '~/types/api'
const route = useRoute()
const api = useApi()
const { can } = useAuth()
const inv = ref<Invoice | null>(null)
const load = async () => { inv.value = await api<Invoice>(`/invoices/${encodeURIComponent(String(route.params.id))}`) }
async function issue() { inv.value = await api<Invoice>(`/invoices/${inv.value!.id}/issue`, { method: 'POST' }) }
onMounted(load)
</script>
<template>
  <div v-if="inv" class="card">
    <h2>{{ inv.number || 'Rascunho' }} · <InvoicesStatus :status="inv.status" /></h2>
    <table><thead><tr><th>Descrição</th><th>Qtd</th><th>Preço</th><th>Desc %</th><th>IVA %</th><th>Líquido</th></tr></thead>
      <tbody><tr v-for="l in inv.lines" :key="l.id"><td>{{ l.description }}</td><td>{{ l.quantity }}</td><td>{{ l.unitPrice }}</td><td>{{ l.discountPercent }}</td><td>{{ l.taxPercent }}</td><td>{{ l.net }}</td></tr></tbody></table>
    <p>Total: {{ inv.total }} {{ inv.currency }} · Pago: {{ inv.paid }} · Em dívida: {{ inv.outstanding }}</p>
    <button v-if="inv.status === 'Draft' && can('Owner', 'Admin', 'Accountant')" @click="issue">Emitir</button>
  </div>
</template>

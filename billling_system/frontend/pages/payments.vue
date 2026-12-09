<script setup lang="ts">
definePageMeta({ middleware: 'role', roles: ['Owner', 'Admin', 'Accountant'] })
const api = useApi()
const ui = useUiStore()
const f = reactive({ customerId: '', invoiceId: '', amount: 0, method: 'Transfer', reference: '', receivedOn: new Date().toISOString().slice(0, 10) })
async function submit() {
  if (!f.customerId || f.amount <= 0) return ui.notify('Cliente e valor são obrigatórios', true)
  await api('/payments', { method: 'POST', body: { ...f, allocations: f.invoiceId ? [{ invoiceId: f.invoiceId, amount: f.amount }] : [] } })
  ui.notify('Pagamento registado')
}
</script>
<template>
  <form class="card" @submit.prevent="submit">
    <h2>Registar pagamento</h2>
    <div class="grid2">
      <div><label>ID do cliente</label><input v-model="f.customerId"></div>
      <div><label>ID da factura (opcional)</label><input v-model="f.invoiceId"></div>
      <div><label>Valor</label><input v-model.number="f.amount" type="number" step="0.01" min="0"></div>
      <div><label>Método</label><select v-model="f.method"><option>Transfer</option><option>Cash</option><option>Multicaixa</option><option>Reference</option></select></div>
      <div><label>Referência</label><input v-model="f.reference"></div>
      <div><label>Data</label><input v-model="f.receivedOn" type="date"></div>
    </div>
    <button type="submit" style="margin-top:1rem">Registar</button>
  </form>
</template>

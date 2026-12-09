<script setup lang="ts">
const api = useApi()
const year = new Date().getFullYear()
const revenue = ref<{ period: string; total: number; count: number }[]>([])
const top = ref<{ customerId: string; name: string; total: number }[]>([])
onMounted(async () => {
  ;[revenue.value, top.value] = await Promise.all([api<typeof revenue.value>(`/reports/revenue?from=${year}-01-01&to=${year}-12-31`), api<typeof top.value>('/reports/top-customers?limit=10')])
})
</script>
<template>
  <div class="card">
    <h2>Facturação {{ year }}</h2>
    <table><thead><tr><th>Mês</th><th>Total</th><th>Facturas</th></tr></thead>
      <tbody><tr v-for="r in revenue" :key="r.period"><td>{{ r.period }}</td><td>{{ r.total.toLocaleString('pt-PT') }}</td><td>{{ r.count }}</td></tr></tbody></table>
    <h2 style="margin-top:2rem">Top clientes</h2>
    <table><tbody><tr v-for="t in top" :key="t.customerId"><td>{{ t.name }}</td><td>{{ t.total.toLocaleString('pt-PT') }}</td></tr></tbody></table>
  </div>
</template>

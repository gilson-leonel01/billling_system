<script setup lang="ts">
const api = useApi()
const aging = ref<{ bucket: string; outstanding: number; count: number }[]>([])
onMounted(async () => { aging.value = await api<typeof aging.value>('/reports/aging') })
</script>
<template>
  <div class="card">
    <h2>Painel</h2>
    <h3>Contas a receber (aging)</h3>
    <table><thead><tr><th>Intervalo</th><th>Em dívida</th><th>Facturas</th></tr></thead>
      <tbody><tr v-for="a in aging" :key="a.bucket"><td>{{ a.bucket }}</td><td>{{ a.outstanding.toLocaleString('pt-PT') }}</td><td>{{ a.count }}</td></tr></tbody></table>
  </div>
</template>

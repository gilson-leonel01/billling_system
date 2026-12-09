<script setup lang="ts">
import type { Customer } from '~/types/api'
const { can } = useAuth()
const { q, data, loading, load, next, prev } = usePagination<Customer>('/customers', 10)
const creating = ref(false)
onMounted(load)
function saved() { creating.value = false; load() }
</script>
<template>
  <div class="card">
    <div class="row" style="margin-bottom:1rem">
      <input v-model.lazy="q" placeholder="Pesquisar por nome">
      <button v-if="can('Owner', 'Admin', 'Accountant')" @click="creating = !creating">{{ creating ? 'Fechar' : '+ Novo cliente' }}</button>
    </div>
    <FormsCustomer v-if="creating" style="margin-bottom:1.5rem" @saved="saved" />
    <p v-if="loading">A carregar…</p>
    <template v-else-if="data">
      <table>
        <thead><tr><th>Nome</th><th>NIF</th><th>Email</th><th>Cidade</th></tr></thead>
        <tbody>
          <tr v-for="c in data.items" :key="c.id"><td>{{ c.name }}</td><td>{{ c.taxId }}</td><td>{{ c.email || '—' }}</td><td>{{ c.address.city }}</td></tr>
          <tr v-if="!data.items.length"><td colspan="4">Sem resultados</td></tr>
        </tbody>
      </table>
      <TablesPager :meta="data.meta" @prev="prev" @next="next" />
    </template>
  </div>
</template>

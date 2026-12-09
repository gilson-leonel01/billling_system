<script setup lang="ts">
const { logout, role } = useAuth()
</script>
<template>
  <div>
    <nav class="row" style="padding:.8rem 1.5rem;background:#fff;border-bottom:1px solid var(--border)">
      <strong style="margin-right:auto">Billing</strong>
      <NuxtLink to="/dashboard">Painel</NuxtLink>
      <NuxtLink to="/customers">Clientes</NuxtLink>
      <NuxtLink to="/payments">Pagamentos</NuxtLink>
      <NuxtLink to="/reports">Relatórios</NuxtLink>
      <span style="color:var(--muted)">{{ role }}</span>
      <button class="secondary" @click="logout">Sair</button>
    </nav>
    <main class="container"><slot /></main>
  </div>
</template>

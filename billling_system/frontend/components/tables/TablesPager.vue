<script setup lang="ts">
import type { PageMeta } from '~/types/api'
defineProps<{ meta: PageMeta }>()
defineEmits<{ prev: []; next: [] }>()
</script>
<template>
  <div class="row" style="justify-content:flex-end;margin-top:1rem">
    <button class="secondary" :disabled="meta.page <= 0" @click="$emit('prev')">‹ Anterior</button>
    <span>Página {{ meta.page + 1 }} de {{ Math.max(meta.totalPages, 1) }} · {{ meta.totalElements }} itens</span>
    <button class="secondary" :disabled="meta.page + 1 >= meta.totalPages" @click="$emit('next')">Seguinte ›</button>
  </div>
</template>

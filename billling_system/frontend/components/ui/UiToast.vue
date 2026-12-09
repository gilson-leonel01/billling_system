<script setup lang="ts">
const ui = useUiStore()
</script>
<template>
  <div v-if="ui.toast" role="status" :style="{ position: 'fixed', bottom: '1rem', right: '1rem', padding: '.8rem 1rem', borderRadius: '8px', color: '#fff', background: ui.toast.error ? 'var(--danger)' : 'var(--text)' }">
    {{ ui.toast.message }}
  </div>
</template>

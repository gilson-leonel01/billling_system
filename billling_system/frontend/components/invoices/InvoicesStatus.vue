<script setup lang="ts">
defineProps<{ status: string }>()
const labels: Record<string, string> = { Draft: 'Rascunho', Issued: 'Emitida', PartiallyPaid: 'Parcial', Paid: 'Paga', Cancelled: 'Anulada', Overdue: 'Vencida' }
</script>
<template><span>{{ labels[status] ?? status }}</span></template>

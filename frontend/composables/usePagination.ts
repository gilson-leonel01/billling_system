import type { Page } from '~/types/api'

export function usePagination<T>(path: string, size = 10) {
  const api = useApi()
  const page = ref(0)
  const q = ref('')
  const data = ref<Page<T> | null>(null)
  const loading = ref(false)

  async function load() {
    loading.value = true
    try {
      const p = new URLSearchParams({ page: String(page.value), size: String(size), q: q.value })
      data.value = await api<Page<T>>(`${path}?${p}`)
    } finally { loading.value = false }
  }
  const next = () => { page.value++; load() }
  const prev = () => { page.value = Math.max(0, page.value - 1); load() }
  watch(q, () => { page.value = 0; load() })
  return { page, q, data, loading, load, next, prev }
}

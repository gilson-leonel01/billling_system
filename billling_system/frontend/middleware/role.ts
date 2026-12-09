import type { Role } from '~/types/api'
/** Usage: definePageMeta({ middleware: 'role', roles: ['Owner','Admin','Accountant'] }) */
export default defineNuxtRouteMiddleware((to) => {
  const roles = to.meta.roles as Role[] | undefined
  const role = useAuthStore().role
  if (roles && (!role || !roles.includes(role))) return navigateTo('/dashboard')
})

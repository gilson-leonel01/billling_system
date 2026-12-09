import { test, expect } from '@playwright/test'
test('redirects anonymous user to login', async ({ page }) => {
  await page.goto('http://localhost:3000/customers')
  await expect(page).toHaveURL(/\/login/)
})

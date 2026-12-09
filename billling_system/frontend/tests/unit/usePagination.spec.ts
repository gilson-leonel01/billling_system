import { describe, it, expect } from 'vitest'
describe('page meta maths', () => {
  it('computes last page correctly', () => {
    const totalPages = (total: number, size: number) => Math.ceil(total / size)
    expect(totalPages(21, 10)).toBe(3)
    expect(totalPages(0, 10)).toBe(0)
  })
})

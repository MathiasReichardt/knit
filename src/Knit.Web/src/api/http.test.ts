import { describe, expect, it } from 'vitest'
import { ApiError, isConfigUnsigned } from './http'

describe('isConfigUnsigned', () => {
  it('is the server refusing an unsigned local config', () =>
    expect(isConfigUnsigned(new ApiError(403, { title: 'x', status: 403, code: 'config_unsigned' }))).toBe(true))
  it('is not any other 403', () =>
    expect(isConfigUnsigned(new ApiError(403, { title: 'x', status: 403, code: 'origin_refused' }))).toBe(false))
  it('is not a network failure', () => expect(isConfigUnsigned(new TypeError('Failed to fetch'))).toBe(false))
})

import { afterEach, describe, expect, it, vi } from 'vitest'
import { followLink } from './linkCheck'
import { resolveLink } from './resolveLink'

function serve(existing: string[]) {
  const fetchMock = vi.fn(async (url: string) => new Response(null, { status: existing.includes(url) ? 200 : 404 }))
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

function deps() {
  return { navigate: vi.fn(), toast: vi.fn() }
}

afterEach(() => vi.unstubAllGlobals())

describe('followLink', () => {
  it.each(['spec.pdf', 'party.map.html'])('opens %s next to a bucket entry in the file viewer', async (name) => {
    const path = `.knit/kb/ideas/${name}`
    serve([`/api/file?path=${encodeURIComponent(path)}`])
    const d = deps()
    await followLink(resolveLink('.knit/kb/ideas', name), name, d)
    expect(d.navigate).toHaveBeenCalledWith({ to: '/file', search: { path } })
    expect(d.toast).not.toHaveBeenCalled()
  })

  it('still opens a bucket sub-folder as a folder card', async () => {
    const fetchMock = serve(['/api/kb/folder/docs/v1.2'])
    const d = deps()
    await followLink(resolveLink('.knit/kb/docs', 'v1.2'), 'v1.2', d)
    expect(d.navigate).toHaveBeenCalledWith({ to: '/kb', search: { folder: 'docs/v1.2' } })
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('reports a link that is neither folder nor file as broken', async () => {
    serve([])
    const d = deps()
    await followLink(resolveLink('.knit/kb/ideas', 'gone.html'), 'gone.html', d)
    expect(d.navigate).not.toHaveBeenCalled()
    expect(d.toast).toHaveBeenCalledWith('error', 'Broken link: KB path "ideas/gone.html" not found')
  })
})

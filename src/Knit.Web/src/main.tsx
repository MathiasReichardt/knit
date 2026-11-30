import './lib/zodConfig'
import { StrictMode, useEffect } from 'react'
import { createRoot } from 'react-dom/client'
import { MutationCache, QueryCache, QueryClient, QueryClientProvider, useQueryClient } from '@tanstack/react-query'
import { RouterProvider, createRouter } from '@tanstack/react-router'
import { routeTree } from './routeTree.gen'
import { connectEvents } from './api/sse'
import { qk } from './api/client'
import { isConfigUnsigned } from './api/http'
import { applyThemeClass, useTheme } from './stores/theme'
import './index.css'

applyThemeClass(useTheme.getState().theme)

const router = createRouter({ routeTree })
// An unsigned config.local.json refuses every call but the root, which names
// it for the banner. The config event usually brings the banner first; a
// refused call is the fallback, and retrying it only delays the banner.
const recheckRoot = (err: unknown) => {
  if (isConfigUnsigned(err)) void queryClient.invalidateQueries({ queryKey: qk.root })
}
const queryClient: QueryClient = new QueryClient({
  queryCache: new QueryCache({ onError: recheckRoot }),
  mutationCache: new MutationCache({ onError: recheckRoot }),
  defaultOptions: {
    queries: { retry: (failures, err) => !isConfigUnsigned(err) && failures < 3 },
  },
})

declare module '@tanstack/react-router' {
  interface Register {
    router: typeof router
  }
}

function SseConnector() {
  const client = useQueryClient()
  useEffect(() => connectEvents({ client }), [client])
  return null
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <SseConnector />
      <RouterProvider router={router} />
    </QueryClientProvider>
  </StrictMode>,
)

import { http, HttpResponse } from 'msw'
import { setupServer } from 'msw/node'

/**
 * The fake API. Tests add the responses they need with `server.use(...)`.
 *
 * Two answers are given by default: several pages ask what the signed-in user is limited to, and unless
 * a test says otherwise, they are not limited; and the Users page asks which accounts are locked, and
 * unless a test says otherwise, none is.
 */
export const server = setupServer(
  http.get('*/api/app/user-access/mine', () => HttpResponse.json({ isLimited: false, assigned: [] })),
  http.get('*/api/app/user-locks', () => HttpResponse.json([])),
)

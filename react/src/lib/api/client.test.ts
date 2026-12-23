import { http, HttpResponse } from 'msw'
import { afterEach, describe, expect, it } from 'vitest'
import { server } from '@/test/server'
import { ApiError, apiFetch, setAccessTokenSource } from './client'

afterEach(() => setAccessTokenSource(() => undefined))

describe('apiFetch', () => {
  it('returns the JSON body', async () => {
    server.use(http.get('*/api/thing', () => HttpResponse.json({ value: 42 })))

    await expect(apiFetch<{ value: number }>('/api/thing')).resolves.toEqual({ value: 42 })
  })

  it('sends the access token as a bearer token', async () => {
    let authorization: string | null = null
    server.use(
      http.get('*/api/thing', ({ request }) => {
        authorization = request.headers.get('authorization')
        return HttpResponse.json({})
      }),
    )
    setAccessTokenSource(() => 'token-123')

    await apiFetch('/api/thing')

    expect(authorization).toBe('Bearer token-123')
  })

  it('sends the anti-forgery token from its cookie on a request that changes something', async () => {
    document.cookie = 'XSRF-TOKEN=abc%2B123; path=/'
    const seen: Record<string, string | null> = {}
    server.use(
      http.post('*/api/thing', ({ request }) => {
        seen.post = request.headers.get('requestverificationtoken')
        return HttpResponse.json({})
      }),
      http.delete('*/api/thing', ({ request }) => {
        seen.delete = request.headers.get('requestverificationtoken')
        return HttpResponse.json({})
      }),
      http.get('*/api/thing', ({ request }) => {
        seen.get = request.headers.get('requestverificationtoken')
        return HttpResponse.json({})
      }),
    )

    await apiFetch('/api/thing', { method: 'POST', body: {} })
    await apiFetch('/api/thing', { method: 'DELETE' })
    await apiFetch('/api/thing')
    document.cookie = 'XSRF-TOKEN=; path=/; max-age=0'

    expect(seen).toEqual({ post: 'abc+123', delete: 'abc+123', get: null })
  })

  it('sends no anti-forgery header when there is no such cookie', async () => {
    let header: string | null = 'unset'
    server.use(
      http.post('*/api/thing', ({ request }) => {
        header = request.headers.get('requestverificationtoken')
        return HttpResponse.json({})
      }),
    )

    await apiFetch('/api/thing', { method: 'POST', body: {} })

    expect(header).toBeNull()
  })

  it('sends a JSON body with the right content type', async () => {
    let received: { contentType: string | null; body: unknown } | undefined
    server.use(
      http.post('*/api/thing', async ({ request }) => {
        received = { contentType: request.headers.get('content-type'), body: await request.json() }
        return HttpResponse.json({})
      }),
    )

    await apiFetch('/api/thing', { method: 'POST', body: { name: 'acme' } })

    expect(received).toEqual({ contentType: 'application/json', body: { name: 'acme' } })
  })

  it('sends a file as a form, leaving the browser to say where its parts divide', async () => {
    let received: { contentType: string | null; name?: string; text?: string } | undefined
    server.use(
      http.post('*/api/thing', async ({ request }) => {
        const contentType = request.headers.get('content-type')
        const file = (await request.formData()).get('file') as File
        received = { contentType, name: file.name, text: await file.text() }
        return HttpResponse.json({})
      }),
    )
    const form = new FormData()
    form.append('file', new File(['rows'], 'wells.xlsx'), 'wells.xlsx')

    await apiFetch('/api/thing', { method: 'POST', body: form })

    expect(received?.contentType).toMatch(/^multipart\/form-data; boundary=/)
    // The file's own name is not asserted: this test environment hands every file on as "blob". A browser sends the name.
    expect(received?.text).toBe('rows')
  })

  it('returns undefined for an empty 204 response', async () => {
    server.use(http.delete('*/api/thing/1', () => new HttpResponse(null, { status: 204 })))

    await expect(apiFetch('/api/thing/1', { method: 'DELETE' })).resolves.toBeUndefined()
  })

  it("throws ApiError with the server's code and message", async () => {
    server.use(
      http.post('*/api/thing', () =>
        HttpResponse.json(
          { error: { code: 'WellStrap:Tenant:ConnectionFailed', message: 'Could not connect to the database.' } },
          { status: 403 },
        ),
      ),
    )

    const error = await apiFetch('/api/thing', { method: 'POST', body: {} }).catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect(error).toMatchObject({
      status: 403,
      code: 'WellStrap:Tenant:ConnectionFailed',
      message: 'Could not connect to the database.',
    })
  })

  it('includes validation details in the message', async () => {
    server.use(
      http.post('*/api/thing', () =>
        HttpResponse.json(
          {
            error: {
              message: 'Your request is not valid!',
              validationErrors: [{ message: 'The Name field is required.', members: ['name'] }],
            },
          },
          { status: 400 },
        ),
      ),
    )

    const error = (await apiFetch('/api/thing', { method: 'POST', body: {} }).catch((e: unknown) => e)) as ApiError

    expect(error.message).toContain('The Name field is required.')
  })

  it('throws ApiError with a plain message when the error body is not JSON', async () => {
    server.use(http.get('*/api/thing', () => new HttpResponse('<html>Bad gateway</html>', { status: 502 })))

    const error = (await apiFetch('/api/thing').catch((e: unknown) => e)) as ApiError

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(502)
    expect(error.message).not.toContain('<html>')
  })
})

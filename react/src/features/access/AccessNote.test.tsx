import { screen, waitFor } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import { server } from '@/test/server'
import { AccessNote } from './AccessNote'
import { accessKinds } from './myAccess'

const mine = (body: object) => server.use(http.get('*/api/app/user-access/mine', () => HttpResponse.json(body)))

describe('AccessNote', () => {
  it('says nothing to someone who is not limited', async () => {
    let asked = 0
    server.use(http.get('*/api/app/user-access/mine', () => (asked++, HttpResponse.json({ isLimited: false, assigned: [] }))))
    const { container } = renderWithProviders(<AccessNote />)
    await waitFor(() => expect(asked).toBe(1))
    expect(container).toBeEmptyDOMElement()
  })

  it('says what a limited user is limited to, by kind', async () => {
    mine({
      isLimited: true,
      assigned: [
        { kind: accessKinds.route, name: 'North Loop' },
        { kind: accessKinds.route, name: 'South Loop' },
        { kind: accessKinds.foreman, name: 'Rosa Delacroix' },
      ],
    })
    renderWithProviders(<AccessNote />)
    const note = await screen.findByRole('note')
    expect(note).toHaveTextContent('Your access is limited to: North Loop, South Loop (routes); Rosa Delacroix (foreman). Wells elsewhere are not shown.')
  })

  it('names the further kinds, and counts wells past three', async () => {
    mine({
      isLimited: true,
      assigned: [
        { kind: accessKinds.status, name: 'To be plugged' },
        { kind: accessKinds.well, name: 'Cottonwood Draw # 4' },
        { kind: accessKinds.well, name: 'Juniper Flat # 1' },
        { kind: accessKinds.well, name: 'Mesa Verde Unit # 12' },
      ],
    })
    renderWithProviders(<AccessNote />)
    expect(await screen.findByRole('note')).toHaveTextContent(
      'Your access is limited to: To be plugged (status); Cottonwood Draw # 4, Juniper Flat # 1, Mesa Verde Unit # 12 (wells). Wells elsewhere are not shown.',
    )
  })

  it('lists one well and counts the rest when more than three are named', async () => {
    mine({
      isLimited: true,
      assigned: [
        { kind: accessKinds.engineer, name: 'E. Okafor' },
        { kind: accessKinds.wellGroup, name: 'Waterflood pilot' },
        { kind: accessKinds.areaOffice, name: 'Midland' },
        ...['Juniper Flat # 1', 'Juniper Flat # 3', 'Juniper Flat # 7', 'Mesa Verde Unit # 12'].map((name) => ({ kind: accessKinds.well, name })),
      ],
    })
    renderWithProviders(<AccessNote />)
    expect(await screen.findByRole('note')).toHaveTextContent(
      'Your access is limited to: E. Okafor (engineer); Waterflood pilot (well group); Midland (area office); Juniper Flat # 1 and 3 more (wells). Wells elsewhere are not shown.',
    )
  })

  it('tells a limited user with nothing assigned to ask an administrator', async () => {
    mine({ isLimited: true, assigned: [] })
    renderWithProviders(<AccessNote />)
    const note = await screen.findByRole('note')
    expect(note).toHaveTextContent('Nothing has been assigned to you yet.')
    expect(note).toHaveTextContent('Ask an administrator.')
  })
})

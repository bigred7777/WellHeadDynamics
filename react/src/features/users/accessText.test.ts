import { describe, expect, it } from 'vitest'
import { accessSummaryText, previewText } from './accessText'
import { accessSummary } from './accessTestData'

describe('accessSummaryText', () => {
  it('says Everything for a user who is not limited', () => {
    expect(accessSummaryText(undefined)).toBe('Everything')
  })

  it('counts what is assigned by kind, in a fixed order, singular and plural', () => {
    expect(accessSummaryText(accessSummary('a', { routes: 2, foremen: 1 }))).toBe('Limited: 2 routes, 1 foreman')
    expect(
      accessSummaryText(accessSummary('a', { superintendents: 1, foremen: 2, batteries: 1, routes: 1, leases: 3, operators: 1 })),
    ).toBe('Limited: 1 operator, 3 leases, 1 route, 1 battery, 2 foremen, 1 superintendent')
    expect(accessSummaryText(accessSummary('a', { batteries: 4, superintendents: 2 }))).toBe('Limited: 4 batteries, 2 superintendents')
  })

  it('counts the further kinds after the first six', () => {
    expect(accessSummaryText(accessSummary('a', { statuses: 1, wells: 3 }))).toBe('Limited: 1 status, 3 wells')
    expect(accessSummaryText(accessSummary('a', { engineers: 1, wellGroups: 1 }))).toBe('Limited: 1 engineer, 1 well group')
    expect(accessSummaryText(accessSummary('a', { routes: 2, areaOffices: 2, engineers: 2, wellGroups: 2, statuses: 2, wells: 1 }))).toBe(
      'Limited: 2 routes, 2 area offices, 2 engineers, 2 well groups, 2 statuses, 1 well',
    )
  })

  it('says so when a limited user has nothing assigned', () => {
    expect(accessSummaryText(accessSummary('a'))).toBe('Limited: nothing assigned')
  })
})

describe('previewText', () => {
  it('says how many wells and batteries a selection reaches', () => {
    expect(previewText({ wells: 48, batteries: 3 })).toBe('This reaches 48 wells and 3 batteries.')
    expect(previewText({ wells: 1, batteries: 1 })).toBe('This reaches 1 well and 1 battery.')
    expect(previewText({ wells: 0, batteries: 0 })).toBe('This reaches no wells and no batteries.')
  })
})

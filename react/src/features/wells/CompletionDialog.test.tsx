import { screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { renderWithProviders } from '@/test/render'
import type { Completion } from './api'
import { CompletionDialog } from './CompletionDialog'
import { answerFormData, canEdit, completion, entry } from './testData'

const interests = ['Working interest (0 to 1)', 'Net oil interest (0 to 1)', 'Net gas interest (0 to 1)']

describe('CompletionDialog', () => {
  it('asks for the interests of a new completion, as its first entry', async () => {
    answerFormData()
    renderWithProviders(<CompletionDialog wellId="well-1" wellboreId="bore-1" onClose={() => {}} />, canEdit)

    const dialog = await screen.findByRole('dialog')
    for (const label of interests) {
      expect(within(dialog).getByLabelText(label)).toBeInTheDocument()
    }
    expect(within(dialog).getByText(/become its first entry of interests/)).toBeInTheDocument()
  })

  it('does not offer the interests of a completion that exists: they have their own history', async () => {
    answerFormData()
    const existing = completion(1, [entry('e1', '2024-03-02')]) as unknown as Completion
    renderWithProviders(<CompletionDialog wellId="well-1" wellboreId="bore-1" completion={existing} onClose={() => {}} />, canEdit)

    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByLabelText('Field')).toBeInTheDocument()
    for (const label of interests) {
      expect(within(dialog).queryByLabelText(label)).not.toBeInTheDocument()
    }
  })
})

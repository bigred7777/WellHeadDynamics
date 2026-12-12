import { CheckField, SelectField, TextField } from '@/components/ui/form-fields'
import { listKinds, offered, useLeases, useListItems, useOperators } from '@/features/setup/api'
import { terms } from '@/lib/terms'
import { depthReferences, type CompletionFields, type DepthReference, type WellboreFields, type WellFields } from './api'
import { numberOrNull, textOrNull } from './format'

// Each group of fields is held as text while it is edited and turned into the API's shape on save.

export interface WellForm {
  leaseId: string
  wellNumber: string
  officialWellNumber: string
  apiNumber: string
  state: string
  county: string
  companyWellId: string
  regulatoryId: string
  auxId1: string
  auxId2: string
  wellGroupId: string
  comments: string
}

export function wellToForm(well?: Partial<WellFields>): WellForm {
  return {
    leaseId: well?.leaseId ?? '',
    wellNumber: well?.wellNumber ?? '',
    officialWellNumber: well?.officialWellNumber ?? '',
    apiNumber: well?.apiNumber ?? '',
    state: well?.state ?? '',
    county: well?.county ?? '',
    companyWellId: well?.companyWellId ?? '',
    regulatoryId: well?.regulatoryId ?? '',
    auxId1: well?.auxId1 ?? '',
    auxId2: well?.auxId2 ?? '',
    wellGroupId: well?.wellGroupId ?? '',
    comments: well?.comments ?? '',
  }
}

export function formToWell(form: WellForm): WellFields {
  return {
    leaseId: form.leaseId,
    wellNumber: form.wellNumber.trim(),
    officialWellNumber: textOrNull(form.officialWellNumber),
    apiNumber: textOrNull(form.apiNumber),
    state: textOrNull(form.state),
    county: textOrNull(form.county),
    companyWellId: textOrNull(form.companyWellId),
    regulatoryId: textOrNull(form.regulatoryId),
    auxId1: textOrNull(form.auxId1),
    auxId2: textOrNull(form.auxId2),
    wellGroupId: form.wellGroupId || null,
    comments: textOrNull(form.comments),
  }
}

interface FieldsProps<T> {
  idPrefix: string
  value: T
  onChange: (value: T) => void
  error?: unknown
}

export function WellFormFields({ idPrefix, value, onChange, error, keepGroupId }: FieldsProps<WellForm> & { keepGroupId?: string | null }) {
  const leases = useLeases()
  const operators = useOperators()
  const groups = useListItems(listKinds.wellGroup)
  const set = (part: Partial<WellForm>) => onChange({ ...value, ...part })
  const id = (name: string) => `${idPrefix}-${name}`

  const lease = leases.data?.find((x) => x.id === value.leaseId)
  const operator = operators.data?.find((x) => x.id === lease?.operatorId)

  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <SelectField id={id('lease')} label="Lease" required empty="Choose a lease" value={value.leaseId} onChange={(leaseId) => set({ leaseId })}>
        {leases.data?.map((x) => (
          <option key={x.id} value={x.id}>
            {x.name} ({x.operatorName})
          </option>
        ))}
      </SelectField>
      <TextField id={id('well-number')} label="Well number" required maxLength={16} value={value.wellNumber} onChange={(wellNumber) => set({ wellNumber })} error={error} field="wellNumber" />
      <TextField
        id={id('api')}
        label="API number"
        maxLength={24}
        inputMode="numeric"
        placeholder="42-501-12345"
        help="10, 12 or 14 digits. Dashes and spaces are fine."
        value={value.apiNumber}
        onChange={(apiNumber) => set({ apiNumber })}
        error={error}
        field="apiNumber"
      />
      <TextField id={id('official-number')} label="Official well number" maxLength={64} value={value.officialWellNumber} onChange={(officialWellNumber) => set({ officialWellNumber })} />
      <TextField id={id('state')} label="State" maxLength={2} placeholder="TX" value={value.state} onChange={(state) => set({ state: state.toUpperCase() })} error={error} field="state" />
      <TextField id={id('county')} label="County" maxLength={64} value={value.county} onChange={(county) => set({ county })} />
      <TextField id={id('company-id')} label={operator?.wellIdLabel ?? 'Company well ID'} maxLength={64} value={value.companyWellId} onChange={(companyWellId) => set({ companyWellId })} />
      <TextField id={id('regulatory-id')} label="Regulatory ID" maxLength={32} value={value.regulatoryId} onChange={(regulatoryId) => set({ regulatoryId })} />
      <TextField id={id('aux1')} label={operator?.auxId1Label ?? 'Auxiliary ID 1'} maxLength={64} value={value.auxId1} onChange={(auxId1) => set({ auxId1 })} />
      <TextField id={id('aux2')} label={operator?.auxId2Label ?? 'Auxiliary ID 2'} maxLength={64} value={value.auxId2} onChange={(auxId2) => set({ auxId2 })} />
      <SelectField id={id('group')} label="Well group" empty="None" value={value.wellGroupId} onChange={(wellGroupId) => set({ wellGroupId })}>
        {offered(groups.data, keepGroupId).map((x) => (
          <option key={x.id} value={x.id}>
            {x.isActive ? x.name : `${x.name} (inactive)`}
          </option>
        ))}
      </SelectField>
      <div className="sm:col-span-2">
        <TextField id={id('comments')} label="Comments" maxLength={2000} value={value.comments} onChange={(comments) => set({ comments })} />
      </div>
    </div>
  )
}

export interface WellboreForm {
  name: string
  latitude: string
  longitude: string
  section: string
  block: string
  survey: string
  footageCalls: string
  generalLocation: string
  drivingDirections: string
  groundElevation: string
  kellyBushingHeight: string
  depthReference: string
  totalDepth: string
  plugBackDepth: string
  kickOffPoint: string
  spudDate: string
  totalDepthDate: string
  proposedDepth: string
  parentWellboreId: string
  endOfCurve: string
  isHorizontal: boolean
  comments: string
}

const text = (value: number | string | null | undefined) => (value === null || value === undefined ? '' : String(value))

export function wellboreToForm(bore?: Partial<WellboreFields>): WellboreForm {
  return {
    name: text(bore?.name),
    latitude: text(bore?.latitude),
    longitude: text(bore?.longitude),
    section: text(bore?.section),
    block: text(bore?.block),
    survey: text(bore?.survey),
    footageCalls: text(bore?.footageCalls),
    generalLocation: text(bore?.generalLocation),
    drivingDirections: text(bore?.drivingDirections),
    groundElevation: text(bore?.groundElevation),
    kellyBushingHeight: text(bore?.kellyBushingHeight),
    depthReference: text(bore?.depthReference),
    totalDepth: text(bore?.totalDepth),
    plugBackDepth: text(bore?.plugBackDepth),
    kickOffPoint: text(bore?.kickOffPoint),
    spudDate: bore?.spudDate ?? '',
    totalDepthDate: bore?.totalDepthDate ?? '',
    proposedDepth: text(bore?.proposedDepth),
    parentWellboreId: bore?.parentWellboreId ?? '',
    endOfCurve: text(bore?.endOfCurve),
    isHorizontal: bore?.isHorizontal ?? false,
    comments: text(bore?.comments),
  }
}

export function formToWellbore(form: WellboreForm): WellboreFields {
  return {
    name: textOrNull(form.name),
    latitude: numberOrNull(form.latitude),
    longitude: numberOrNull(form.longitude),
    section: textOrNull(form.section),
    block: textOrNull(form.block),
    survey: textOrNull(form.survey),
    footageCalls: textOrNull(form.footageCalls),
    generalLocation: textOrNull(form.generalLocation),
    drivingDirections: textOrNull(form.drivingDirections),
    groundElevation: numberOrNull(form.groundElevation),
    kellyBushingHeight: numberOrNull(form.kellyBushingHeight),
    depthReference: (numberOrNull(form.depthReference) as DepthReference | null) ?? null,
    totalDepth: numberOrNull(form.totalDepth),
    plugBackDepth: numberOrNull(form.plugBackDepth),
    kickOffPoint: numberOrNull(form.kickOffPoint),
    spudDate: form.spudDate || null,
    totalDepthDate: form.totalDepthDate || null,
    proposedDepth: numberOrNull(form.proposedDepth),
    parentWellboreId: form.parentWellboreId || null,
    endOfCurve: numberOrNull(form.endOfCurve),
    isHorizontal: form.isHorizontal,
    comments: textOrNull(form.comments),
  }
}

export function WellboreFormFields({ idPrefix, value, onChange, error }: FieldsProps<WellboreForm>) {
  const set = (part: Partial<WellboreForm>) => onChange({ ...value, ...part })
  const id = (name: string) => `${idPrefix}-${name}`
  const feet = { type: 'number', step: 'any', min: 0, inputMode: 'decimal' } as const

  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <TextField id={id('name')} label="Wellbore name" maxLength={64} placeholder="Original hole" value={value.name} onChange={(name) => set({ name })} />
      <div className="flex items-end pb-2">
        <CheckField label="Horizontal" checked={value.isHorizontal} onChange={(isHorizontal) => set({ isHorizontal })} />
      </div>
      <TextField id={id('latitude')} label="Latitude" type="number" step="any" min={-90} max={90} placeholder="32.123456" value={value.latitude} onChange={(latitude) => set({ latitude })} error={error} field="latitude" />
      <TextField id={id('longitude')} label="Longitude" type="number" step="any" min={-180} max={180} placeholder="-102.123456" value={value.longitude} onChange={(longitude) => set({ longitude })} />
      <TextField id={id('total-depth')} label="Total depth (ft)" {...feet} value={value.totalDepth} onChange={(totalDepth) => set({ totalDepth })} />
      <TextField id={id('plug-back')} label="Plug-back depth (ft)" {...feet} value={value.plugBackDepth} onChange={(plugBackDepth) => set({ plugBackDepth })} error={error} field="plugBackDepth" />
      <TextField id={id('ground')} label="Ground elevation (ft)" type="number" step="any" value={value.groundElevation} onChange={(groundElevation) => set({ groundElevation })} />
      <TextField id={id('kb')} label="Kelly bushing above ground (ft)" {...feet} value={value.kellyBushingHeight} onChange={(kellyBushingHeight) => set({ kellyBushingHeight })} />
      <SelectField id={id('reference')} label="Depths measured from" empty="Not recorded" value={value.depthReference} onChange={(depthReference) => set({ depthReference })}>
        {depthReferences.map((x) => (
          <option key={x.value} value={x.value}>
            {x.label}
          </option>
        ))}
      </SelectField>
      <TextField id={id('kickoff')} label="Kick-off point (ft)" {...feet} value={value.kickOffPoint} onChange={(kickOffPoint) => set({ kickOffPoint })} />
      <TextField id={id('end-of-curve')} label="End of curve (ft)" {...feet} value={value.endOfCurve} onChange={(endOfCurve) => set({ endOfCurve })} />
      <TextField id={id('spud')} label="Spud date" type="date" value={value.spudDate} onChange={(spudDate) => set({ spudDate })} />
      <TextField id={id('td-date')} label="Reached TD on" type="date" value={value.totalDepthDate} onChange={(totalDepthDate) => set({ totalDepthDate })} />
      <TextField id={id('proposed-depth')} label="Proposed depth (ft)" {...feet} value={value.proposedDepth} onChange={(proposedDepth) => set({ proposedDepth })} />
      <TextField id={id('section')} label="Section" maxLength={64} value={value.section} onChange={(section) => set({ section })} />
      <TextField id={id('block')} label="Block" maxLength={64} value={value.block} onChange={(block) => set({ block })} />
      <TextField id={id('survey')} label="Survey" maxLength={64} value={value.survey} onChange={(survey) => set({ survey })} />
      <TextField id={id('footage')} label="Footage calls" maxLength={64} placeholder="660 FNL & 1980 FEL" value={value.footageCalls} onChange={(footageCalls) => set({ footageCalls })} />
      <TextField id={id('location')} label="General location" maxLength={256} value={value.generalLocation} onChange={(generalLocation) => set({ generalLocation })} />
      <div className="sm:col-span-2">
        <TextField id={id('directions')} label="Driving directions" maxLength={4000} value={value.drivingDirections} onChange={(drivingDirections) => set({ drivingDirections })} />
      </div>
      <div className="sm:col-span-2">
        <TextField id={id('comments')} label="Comments" maxLength={2000} value={value.comments} onChange={(comments) => set({ comments })} />
      </div>
    </div>
  )
}

export interface CompletionForm {
  name: string
  fieldId: string
  regulatoryId: string
  regulatoryLeaseName: string
  regulatoryWellNumber: string
  workingInterest: string
  netOilInterest: string
  netGasInterest: string
  oilGravity: string
  waterSpecificGravity: string
  gasSpecificGravity: string
  auxId1: string
  auxId2: string
  comments: string
}

export function completionToForm(c?: Partial<CompletionFields>): CompletionForm {
  return {
    name: text(c?.name),
    fieldId: text(c?.fieldId),
    regulatoryId: text(c?.regulatoryId),
    regulatoryLeaseName: text(c?.regulatoryLeaseName),
    regulatoryWellNumber: text(c?.regulatoryWellNumber),
    workingInterest: text(c?.workingInterest),
    netOilInterest: text(c?.netOilInterest),
    netGasInterest: text(c?.netGasInterest),
    oilGravity: text(c?.oilGravity),
    waterSpecificGravity: text(c?.waterSpecificGravity),
    gasSpecificGravity: text(c?.gasSpecificGravity),
    auxId1: text(c?.auxId1),
    auxId2: text(c?.auxId2),
    comments: text(c?.comments),
  }
}

export function formToCompletion(form: CompletionForm): CompletionFields {
  return {
    name: textOrNull(form.name),
    fieldId: form.fieldId || null,
    regulatoryId: textOrNull(form.regulatoryId),
    regulatoryLeaseName: textOrNull(form.regulatoryLeaseName),
    regulatoryWellNumber: textOrNull(form.regulatoryWellNumber),
    workingInterest: numberOrNull(form.workingInterest),
    netOilInterest: numberOrNull(form.netOilInterest),
    netGasInterest: numberOrNull(form.netGasInterest),
    oilGravity: numberOrNull(form.oilGravity),
    waterSpecificGravity: numberOrNull(form.waterSpecificGravity),
    gasSpecificGravity: numberOrNull(form.gasSpecificGravity),
    auxId1: textOrNull(form.auxId1),
    auxId2: textOrNull(form.auxId2),
    comments: textOrNull(form.comments),
  }
}

/**
 * A completion's own fields. The three interests are asked for only when the completion is being
 * created: they become its first entry of interests, and change afterwards through that history.
 */
export function CompletionFormFields({
  idPrefix,
  value,
  onChange,
  error,
  keepFieldId,
  withInterests = true,
}: FieldsProps<CompletionForm> & { keepFieldId?: string | null; withInterests?: boolean }) {
  const fields = useListItems(listKinds.field)
  const set = (part: Partial<CompletionForm>) => onChange({ ...value, ...part })
  const id = (name: string) => `${idPrefix}-${name}`
  const fraction = { type: 'number', step: 'any', min: 0, max: 1, inputMode: 'decimal', placeholder: '0.875' } as const

  return (
    <div className="grid gap-4 sm:grid-cols-2">
      <TextField id={id('name')} label={`${terms.completion} name`} maxLength={64} value={value.name} onChange={(name) => set({ name })} />
      <SelectField id={id('field')} label="Field" empty="None" value={value.fieldId} onChange={(fieldId) => set({ fieldId })}>
        {offered(fields.data, keepFieldId).map((x) => (
          <option key={x.id} value={x.id}>
            {x.isActive ? x.name : `${x.name} (inactive)`}
          </option>
        ))}
      </SelectField>
      {withInterests && (
        <>
          <TextField id={id('working')} label="Working interest (0 to 1)" {...fraction} value={value.workingInterest} onChange={(workingInterest) => set({ workingInterest })} error={error} field="workingInterest" />
          <TextField id={id('net-oil')} label="Net oil interest (0 to 1)" {...fraction} value={value.netOilInterest} onChange={(netOilInterest) => set({ netOilInterest })} />
          <TextField id={id('net-gas')} label="Net gas interest (0 to 1)" {...fraction} value={value.netGasInterest} onChange={(netGasInterest) => set({ netGasInterest })} />
        </>
      )}
      <TextField id={id('oil-gravity')} label="Oil gravity (°API)" type="number" step="any" min={0} max={100} value={value.oilGravity} onChange={(oilGravity) => set({ oilGravity })} />
      <TextField id={id('water-sg')} label="Water specific gravity" type="number" step="any" min={0} max={3} value={value.waterSpecificGravity} onChange={(waterSpecificGravity) => set({ waterSpecificGravity })} />
      <TextField id={id('gas-sg')} label="Gas specific gravity" type="number" step="any" min={0} max={3} value={value.gasSpecificGravity} onChange={(gasSpecificGravity) => set({ gasSpecificGravity })} />
      <TextField id={id('regulatory-id')} label="Regulatory ID" maxLength={32} value={value.regulatoryId} onChange={(regulatoryId) => set({ regulatoryId })} />
      <TextField id={id('regulatory-lease')} label="Regulatory lease name" maxLength={64} value={value.regulatoryLeaseName} onChange={(regulatoryLeaseName) => set({ regulatoryLeaseName })} />
      <TextField id={id('regulatory-well')} label="Regulatory well number" maxLength={64} value={value.regulatoryWellNumber} onChange={(regulatoryWellNumber) => set({ regulatoryWellNumber })} />
      <TextField id={id('aux1')} label="Auxiliary ID 1" maxLength={64} value={value.auxId1} onChange={(auxId1) => set({ auxId1 })} />
      <TextField id={id('aux2')} label="Auxiliary ID 2" maxLength={64} value={value.auxId2} onChange={(auxId2) => set({ auxId2 })} />
      <div className="sm:col-span-2">
        <TextField id={id('comments')} label="Comments" maxLength={2000} value={value.comments} onChange={(comments) => set({ comments })} />
      </div>
    </div>
  )
}

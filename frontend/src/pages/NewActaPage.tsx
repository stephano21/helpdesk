import { useEffect, useMemo, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { useMutation, useQuery } from '@tanstack/react-query'
import { ArrowLeft } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type { Asset, AssetCondition, AssetStatus, Assignment, Employee, Paged } from '../lib/types'
import { assetConditionLabel, assetStatusLabel } from '../lib/format'
import { Badge, Button, EmptyState, ErrorNote, Field, Input, Loading, PageHeader, Panel, Tag, Textarea } from '../components/ui'
import { Combobox, optionsFrom } from '../components/Combobox'
import { SignaturePicker, useSavedSignatures } from '../components/SignaturePicker'

type Mode = 'entrega' | 'devolucion'

export default function NewActaPage() {
  const [params] = useSearchParams()
  const navigate = useNavigate()

  const [mode, setMode] = useState<Mode>(params.get('tipo') === 'devolucion' ? 'devolucion' : 'entrega')
  const [employeeId, setEmployeeId] = useState(params.get('empleado') ?? '')
  const [actaDate, setActaDate] = useState(new Date().toISOString().slice(0, 10))
  const [observations, setObservations] = useState('')
  const [expectedReturnAt, setExpectedReturnAt] = useState('')
  const [selectedAssets, setSelectedAssets] = useState<string[]>(params.get('equipo') ? [params.get('equipo')!] : [])
  const [returnLines, setReturnLines] = useState<Record<string, { condition: AssetCondition; newStatus: AssetStatus }>>({})
  const [signatureId, setSignatureId] = useState<string | null>(null)
  const [isLegacy, setIsLegacy] = useState(false)
  const [legacySequence, setLegacySequence] = useState('')
  const [legacyNumber, setLegacyNumber] = useState('')
  const [error, setError] = useState<string | null>(null)

  const savedSignatures = useSavedSignatures()

  // La firma predeterminada de TI se preselecciona: es la que se usa en casi todas las actas.
  useEffect(() => {
    if (signatureId || !savedSignatures.data) return
    const preferred = savedSignatures.data.find((s) => s.isDefault)
    if (preferred) setSignatureId(preferred.id)
  }, [savedSignatures.data, signatureId])

  const employees = useQuery({
    queryKey: ['employees-all'],
    queryFn: async () => (await api.get<Paged<Employee>>('/employees', { params: { pageSize: 200, status: 'Active' } })).data.items,
  })

  const availableAssets = useQuery({
    queryKey: ['assets-available'],
    queryFn: async () => (await api.get<Paged<Asset>>('/assets', { params: { status: 'Available', pageSize: 200 } })).data.items,
    enabled: mode === 'entrega',
  })

  const heldAssets = useQuery({
    queryKey: ['employee-active-assets', employeeId],
    queryFn: async () => (await api.get<Assignment[]>(`/employees/${employeeId}/assets`)).data,
    enabled: mode === 'devolucion' && Boolean(employeeId),
  })

  // Al cargar los equipos en poder de la persona, cada línea arranca en "Bueno / Disponible".
  useEffect(() => {
    if (mode !== 'devolucion' || !heldAssets.data) return
    setReturnLines((current) => {
      const next = { ...current }
      for (const assignment of heldAssets.data!) {
        next[assignment.id] ??= { condition: assignment.conditionOnDelivery, newStatus: 'Available' }
      }
      return next
    })
  }, [mode, heldAssets.data])

  const selectedReturns = useMemo(
    () => (heldAssets.data ?? []).filter((assignment) => selectedAssets.includes(assignment.id)),
    [heldAssets.data, selectedAssets],
  )

  const create = useMutation({
    mutationFn: async () => {
      if (mode === 'entrega') {
        const { data } = await api.post<{ id: string }>('/actas/delivery', {
          employeeId,
          assetIds: selectedAssets,
          actaDate,
          observations: observations || null,
          expectedReturnAt: expectedReturnAt ? new Date(expectedReturnAt).toISOString() : null,
          emitterSignatureId: signatureId,
          legacy: legacyPayload(),
        })
        return data
      }

      const { data } = await api.post<{ id: string }>('/actas/return', {
        employeeId,
        actaDate,
        observations: observations || null,
        receiverSignatureId: signatureId,
        legacy: legacyPayload(),
        lines: selectedReturns.map((assignment) => ({
          assignmentId: assignment.id,
          conditionOnReturn: returnLines[assignment.id]?.condition ?? 'Good',
          newStatus: returnLines[assignment.id]?.newStatus ?? 'Available',
        })),
      })
      return data
    },
    onSuccess: (data) => navigate(`/actas/${data.id}`),
    onError: (cause) => setError(errorMessage(cause, 'No se pudo emitir el acta.')),
  })

  /** Numeración manual sólo cuando el modo histórico está activo; si no, el correlativo es automático. */
  function legacyPayload() {
    if (!isLegacy) return null
    return {
      sequence: legacySequence ? Number(legacySequence) : null,
      number: legacyNumber.trim() || null,
    }
  }

  function toggle(id: string) {
    setSelectedAssets((current) => (current.includes(id) ? current.filter((value) => value !== id) : [...current, id]))
  }

  function changeMode(next: Mode) {
    setMode(next)
    setSelectedAssets([])
  }

  const canSubmit = Boolean(employeeId) && selectedAssets.length > 0

  return (
    <>
      <Link to="/actas" className="mb-4 inline-flex items-center gap-1.5 text-[13px]" style={{ color: 'var(--text-muted)' }}>
        <ArrowLeft size={14} /> Actas
      </Link>

      <PageHeader
        eyebrow="Nueva"
        title={mode === 'entrega' ? 'Acta de entrega' : 'Acta de devolución'}
        description={
          mode === 'entrega'
            ? 'El departamento de TI entrega equipos a una persona. El número y el PDF se generan al emitirla.'
            : 'La persona devuelve equipos al departamento de TI. Indique en qué estado vuelve cada uno.'
        }
      />

      <div className="mb-4 inline-flex rounded-sm border p-0.5" style={{ borderColor: 'var(--line)', background: 'var(--panel)' }} role="tablist">
        {(['entrega', 'devolucion'] as Mode[]).map((value) => (
          <button
            key={value}
            type="button"
            role="tab"
            aria-selected={mode === value}
            onClick={() => changeMode(value)}
            className="rounded-sm px-3.5 py-1.5 text-[13px] font-semibold transition-colors"
            style={mode === value ? { background: 'var(--brand)', color: '#fff' } : { color: 'var(--text-muted)' }}
          >
            {value === 'entrega' ? 'Entrega' : 'Devolución'}
          </button>
        ))}
      </div>

      <form onSubmit={(e) => { e.preventDefault(); setError(null); create.mutate() }} className="grid gap-4 lg:grid-cols-[1fr_320px]">
        <div className="space-y-4">
          <Panel title={mode === 'entrega' ? 'Quién recibe' : 'Quién devuelve'}>
            <div className="px-4 py-4">
              <Combobox
                label="Persona"
                required
                value={employeeId}
                onChange={(next) => { setEmployeeId(next); setSelectedAssets([]) }}
                placeholder="Seleccione una persona"
                searchPlaceholder="Nombre, cargo o área…"
                emptyMessage="Ninguna persona coincide"
                options={(employees.data ?? []).map((employee) => ({
                  value: employee.id,
                  label: employee.fullName,
                  hint: [employee.position, employee.department].filter(Boolean).join(' · ') || undefined,
                }))}
              />
            </div>
          </Panel>

          <Panel title={mode === 'entrega' ? 'Equipos a entregar' : 'Equipos a devolver'}>
            {mode === 'entrega' ? (
              availableAssets.isLoading ? <Loading /> :
              (availableAssets.data?.length ?? 0) === 0 ? (
                <EmptyState title="No hay equipos disponibles" description="Todos los equipos están asignados, en reparación o dados de baja." />
              ) : (
                <ul className="max-h-[420px] overflow-y-auto">
                  {availableAssets.data!.map((asset) => (
                    <li key={asset.id} className="border-b last:border-0" style={{ borderColor: 'var(--line)' }}>
                      <label className="flex cursor-pointer items-center gap-3 px-4 py-2.5 hover:bg-[color-mix(in_oklab,var(--brand)_5%,transparent)]">
                        <input type="checkbox" checked={selectedAssets.includes(asset.id)} onChange={() => toggle(asset.id)} />
                        <span className="min-w-0 flex-1">
                          <span className="flex items-center gap-2">
                            <Tag>{asset.assetTag}</Tag>
                            <span className="truncate text-[13px] font-semibold">{asset.name}</span>
                          </span>
                          <span className="mt-0.5 block truncate text-[12px]" style={{ color: 'var(--text-muted)' }}>
                            {asset.categoryName}
                            {asset.serialNumber && ` · serie ${asset.serialNumber}`}
                            {asset.storage && ` · ${asset.storage}`}
                          </span>
                        </span>
                        <Badge>{assetConditionLabel[asset.condition]}</Badge>
                      </label>
                    </li>
                  ))}
                </ul>
              )
            ) : !employeeId ? (
              <EmptyState title="Elija primero la persona" description="Se listarán los equipos que tiene en su poder." />
            ) : heldAssets.isLoading ? <Loading /> :
              (heldAssets.data?.length ?? 0) === 0 ? (
                <EmptyState title="Esta persona no tiene equipos" description="No hay nada que devolver." />
              ) : (
                <ul className="max-h-[420px] overflow-y-auto">
                  {heldAssets.data!.map((assignment) => {
                    const checked = selectedAssets.includes(assignment.id)
                    return (
                      <li key={assignment.id} className="border-b last:border-0" style={{ borderColor: 'var(--line)' }}>
                        <div className="px-4 py-3">
                          <label className="flex cursor-pointer items-center gap-3">
                            <input type="checkbox" checked={checked} onChange={() => toggle(assignment.id)} />
                            <span className="min-w-0 flex-1">
                              <span className="flex items-center gap-2">
                                <Tag>{assignment.assetTag}</Tag>
                                <span className="truncate text-[13px] font-semibold">{assignment.assetName}</span>
                              </span>
                              <span className="mt-0.5 block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                                {assignment.categoryName} · entregado {assetConditionLabel[assignment.conditionOnDelivery].toLowerCase()}
                              </span>
                            </span>
                          </label>

                          {checked && (
                            <div className="mt-3 grid gap-3 pl-7 sm:grid-cols-2">
                              <Combobox
                                label="Vuelve en estado"
                                value={returnLines[assignment.id]?.condition ?? 'Good'}
                                onChange={(next) => setReturnLines({
                                  ...returnLines,
                                  [assignment.id]: {
                                    condition: next as AssetCondition,
                                    newStatus: returnLines[assignment.id]?.newStatus ?? 'Available',
                                  },
                                })}
                                options={optionsFrom(assetConditionLabel)}
                              />

                              <Combobox
                                label="Queda como"
                                value={returnLines[assignment.id]?.newStatus ?? 'Available'}
                                onChange={(next) => setReturnLines({
                                  ...returnLines,
                                  [assignment.id]: {
                                    condition: returnLines[assignment.id]?.condition ?? 'Good',
                                    newStatus: next as AssetStatus,
                                  },
                                })}
                                options={(['Available', 'InRepair', 'Retired', 'Lost'] as AssetStatus[])
                                  .map((value) => ({ value, label: assetStatusLabel[value] }))}
                              />
                            </div>
                          )}
                        </div>
                      </li>
                    )
                  })}
                </ul>
              )}
          </Panel>
        </div>

        <div className="space-y-4">
          <Panel title="Datos del acta">
            <div className="space-y-4 px-4 py-4">
              <Field label="Fecha" required>
                <Input type="date" value={actaDate} onChange={(e) => setActaDate(e.target.value)} required />
              </Field>

              {mode === 'entrega' && (
                <Field label="Devolución prevista" hint="Opcional. Sirve para avisar de préstamos vencidos.">
                  <Input type="date" value={expectedReturnAt} onChange={(e) => setExpectedReturnAt(e.target.value)} />
                </Field>
              )}

              <Field label="Observaciones">
                <Textarea rows={4} value={observations} onChange={(e) => setObservations(e.target.value)} placeholder="Accesorios incluidos, detalles del estado, acuerdos…" />
              </Field>

              <div className="rounded-sm border p-3" style={{ borderColor: 'var(--line)' }}>
                <label className="flex cursor-pointer items-start gap-2.5">
                  <input
                    type="checkbox"
                    className="mt-0.5"
                    checked={isLegacy}
                    onChange={(e) => setIsLegacy(e.target.checked)}
                  />
                  <span>
                    <span className="block text-[13px] font-semibold">Acta histórica</span>
                    <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                      Para cargar un acta que ya se firmó en papel, con su número y su fecha originales.
                    </span>
                  </span>
                </label>

                {isLegacy && (
                  <div className="mt-3 space-y-3 border-t pt-3" style={{ borderColor: 'var(--line)' }}>
                    <Field label="Correlativo del papel" hint="El número impreso. Ej.: 47 produce ACT-IC-000-047.">
                      <Input
                        type="number"
                        min={1}
                        value={legacySequence}
                        onChange={(e) => setLegacySequence(e.target.value)}
                        placeholder="47"
                      />
                    </Field>

                    <Field
                      label="Número completo"
                      hint="Sólo si el papel usa otro formato. Si lo deja vacío se arma con el prefijo de la empresa."
                    >
                      <Input
                        value={legacyNumber}
                        onChange={(e) => setLegacyNumber(e.target.value.toUpperCase())}
                        placeholder="ACT-IC-000-047"
                      />
                    </Field>

                    <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
                      La fecha de arriba es la del papel: con ella se registra la tenencia del equipo,
                      de modo que la cadena de custodia queda en orden. El correlativo automático sube
                      hasta este número para que las actas nuevas continúen después.
                      Al guardar, suba el escaneo del original firmado.
                    </p>
                  </div>
                )}
              </div>

              <div>
                <span className="eyebrow">
                  {mode === 'entrega' ? 'Firma de TI como emisor' : 'Firma de TI como receptor'}
                </span>
                <div className="mt-1.5">
                  <SignaturePicker
                    value={signatureId}
                    onChange={setSignatureId}
                    emptyHint="No hay firmas guardadas. Regístrelas en Configuración → Firmas de TI y el acta saldrá firmada por TI de una vez."
                  />
                </div>
                <p className="mt-1.5 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                  Opcional. Si elige una, el acta se emite ya firmada por el departamento de TI y
                  sólo queda pendiente la firma de la otra parte.
                </p>
              </div>

              <p className="text-[13px]" style={{ color: 'var(--text-muted)' }}>
                {selectedAssets.length} equipo(s) seleccionado(s).
              </p>

              {error && <ErrorNote message={error} />}

              <Button type="submit" variant="primary" className="w-full" disabled={!canSubmit} loading={create.isPending}>
                Emitir acta y generar PDF
              </Button>
            </div>
          </Panel>
        </div>
      </form>
    </>
  )
}

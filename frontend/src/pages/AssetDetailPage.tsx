import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, Copy, FileText, MapPin, Pencil } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type {
  Asset, AssetCategory, AssetCondition, AssetHistoryEntry, AssetStatus, Assignment, Location,
} from '../lib/types'
import {
  assetConditionLabel, assetStatusLabel, assignmentStatusLabel, formatDate, formatDateTime, formatMoney,
} from '../lib/format'
import { Badge, Button, ErrorNote, Eyebrow, Field, Input, Loading, PageHeader, Panel, Tag, Textarea } from '../components/ui'
import { Combobox, optionsFrom } from '../components/Combobox'
import { SignaturePicker } from '../components/SignaturePicker'
import { AssetDialog } from '../components/AssetDialog'
import { EditAssetDialog } from '../components/EditAssetDialog'

export default function AssetDetailPage() {
  const { id = '' } = useParams()
  const [placing, setPlacing] = useState(false)
  const [releasing, setReleasing] = useState<Assignment | null>(null)
  const [duplicating, setDuplicating] = useState(false)
  const [editing, setEditing] = useState(false)

  // Sólo hacen falta para los diálogos de editar y duplicar, así que se piden al abrirlos.
  const categories = useQuery({
    queryKey: ['asset-categories'],
    queryFn: async () => (await api.get<AssetCategory[]>('/asset-categories')).data,
    enabled: duplicating || editing,
  })

  const locationList = useQuery({
    queryKey: ['locations'],
    queryFn: async () => (await api.get<Location[]>('/locations')).data,
    enabled: duplicating || editing,
  })

  const asset = useQuery({
    queryKey: ['asset', id],
    queryFn: async () => (await api.get<Asset>(`/assets/${id}`)).data,
  })

  const assignments = useQuery({
    queryKey: ['asset-assignments', id],
    queryFn: async () => (await api.get<{ items: Assignment[] }>('/assignments', { params: { assetId: id, pageSize: 100 } })).data.items,
  })

  const history = useQuery({
    queryKey: ['asset-history', id],
    queryFn: async () => (await api.get<AssetHistoryEntry[]>(`/assets/${id}/history`)).data,
  })

  if (asset.isLoading || !asset.data) return <Loading />
  const item = asset.data
  const active = assignments.data?.find((a) => a.status === 'Active') ?? null

  return (
    <>
      <Link to="/equipos" className="mb-4 inline-flex items-center gap-1.5 text-[13px]" style={{ color: 'var(--text-muted)' }}>
        <ArrowLeft size={14} /> Equipos
      </Link>

      <PageHeader
        eyebrow={item.categoryName}
        title={item.name}
        description={[item.brand, item.model].filter(Boolean).join(' ') || undefined}
        actions={
          <>
            <Tag>{item.assetTag}</Tag>
            <Badge tone={item.status === 'Assigned' || item.status === 'InService' ? 'brand' : item.status === 'Available' ? 'good' : 'warning'}>
              {assetStatusLabel[item.status]}
            </Badge>
            <Button onClick={() => setEditing(true)} title="Editar la ficha y el estado del equipo">
              <Pencil size={14} /> Editar
            </Button>
            <Button
              onClick={() => setDuplicating(true)}
              title="Registrar más equipos iguales copiando estos datos"
            >
              <Copy size={14} /> Duplicar
            </Button>
          </>
        }
      />

      <div className="grid gap-4 lg:grid-cols-[340px_1fr]">
        <div className="space-y-4">
          <Panel title="Ficha">
            <dl className="divide-y" style={{ borderColor: 'var(--line)' }}>
              <Row term="Serie" value={item.serialNumber ? <Tag quiet>{item.serialNumber}</Tag> : '—'} />
              {item.macAddress && <Row term="MAC" value={<Tag quiet>{item.macAddress}</Tag>} />}
              {item.imeiOrPhoneNumber && <Row term="IMEI / teléfono" value={item.imeiOrPhoneNumber} />}
              <Row term="Características" value={item.characteristics ?? '—'} />
              <Row term="Almacenamiento" value={item.storage ?? '—'} />
              <Row term="Condición" value={assetConditionLabel[item.condition]} />
              <Row
                term="Ubicación"
                value={item.locationName
                  ? <Link to={`/equipos?ubicacion=${item.locationId}`} className="hover:underline">{item.locationName}</Link>
                  : '—'}
              />
              <Row term="Comprado" value={formatDate(item.purchaseDate)} />
              <Row term="Costo" value={formatMoney(item.purchaseCost)} />
              <Row term="Proveedor" value={item.supplierName ?? '—'} />
              <Row term="Factura" value={item.invoiceNumber ?? '—'} />
              <Row term="Garantía hasta" value={formatDate(item.warrantyUntil)} />
            </dl>
          </Panel>

          {item.notes && (
            <Panel title="Notas">
              <p className="px-4 py-3 text-[13px] whitespace-pre-wrap">{item.notes}</p>
            </Panel>
          )}
        </div>

        <div className="space-y-4">
          {/*
            La cadena de custodia es la respuesta a la pregunta que motiva el sistema:
            "este equipo, ¿por manos de quién ha pasado?". Cada eslabón enlaza su acta.
            Un eslabón puede ser una persona o una ubicación de la oficina: el televisor de la
            sala no lo tiene nadie, pero sí hay quién responde por él.
          */}
          <Panel
            title="Cadena de custodia"
            action={
              item.status === 'Available'
                ? (
                  <div className="flex flex-wrap gap-2">
                    <Link to={`/actas/nueva?tipo=entrega&equipo=${item.id}`}><Button variant="primary">Entregar a una persona</Button></Link>
                    <Button onClick={() => setPlacing(true)}><MapPin size={13} /> Poner en servicio</Button>
                  </div>
                )
                : item.status === 'InService' && active
                  ? <Button onClick={() => setReleasing(active)}>Retirar de servicio</Button>
                  : item.currentAssignment?.kind === 'Employee'
                    ? <Link to={`/actas/nueva?tipo=devolucion&empleado=${item.currentAssignment.employeeId}`}><Button>Registrar devolución</Button></Link>
                    : null
            }
          >
            {assignments.isLoading ? (
              <Loading />
            ) : (assignments.data?.length ?? 0) === 0 ? (
              <p className="px-4 py-8 text-center text-[13px]" style={{ color: 'var(--text-muted)' }}>
                Este equipo nunca ha sido entregado ni puesto en servicio. Al hacerlo se abrirá el
                primer eslabón de su cadena.
              </p>
            ) : (
              <ol className="custody-rail px-4 py-4">
                {assignments.data!.map((assignment, index) => (
                  <li
                    key={assignment.id}
                    className="custody-node pb-5 last:pb-0"
                    data-state={assignment.status === 'Active' ? 'open' : 'closed'}
                    style={{ animationDelay: `${index * 45}ms` }}
                  >
                    <div className="flex flex-wrap items-center gap-2">
                      {assignment.kind === 'Location' ? (
                        <span className="inline-flex items-center gap-1.5 text-[14px] font-bold">
                          <MapPin size={14} aria-hidden style={{ color: 'var(--text-muted)' }} />
                          {assignment.locationName}
                        </span>
                      ) : (
                        <Link to={`/personas/${assignment.employeeId}`} className="text-[14px] font-bold hover:underline">
                          {assignment.employeeName}
                        </Link>
                      )}
                      <Badge tone={assignment.status === 'Active' ? 'brand' : 'neutral'}>
                        {assignmentStatusLabel[assignment.status]}
                      </Badge>
                      {assignment.kind === 'Location' && <Badge>En servicio</Badge>}
                    </div>

                    <p className="mt-0.5 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                      {formatDate(assignment.assignedAt)} → {assignment.returnedAt ? formatDate(assignment.returnedAt) : 'en curso'}
                      {' · '}entregado {assetConditionLabel[assignment.conditionOnDelivery].toLowerCase()}
                      {assignment.conditionOnReturn && ` · devuelto ${assetConditionLabel[assignment.conditionOnReturn].toLowerCase()}`}
                    </p>

                    <div className="mt-2 flex flex-wrap gap-2">
                      {assignment.deliveryActaId && (
                        <Link to={`/actas/${assignment.deliveryActaId}`} className="inline-flex items-center gap-1.5 rounded-sm border px-2 py-1 text-[11px] font-semibold" style={{ borderColor: 'var(--line)' }}>
                          <FileText size={12} /> {assignment.deliveryActaNumber}
                        </Link>
                      )}
                      {assignment.returnActaId && (
                        <Link to={`/actas/${assignment.returnActaId}`} className="inline-flex items-center gap-1.5 rounded-sm border px-2 py-1 text-[11px] font-semibold" style={{ borderColor: 'var(--line)' }}>
                          <FileText size={12} /> {assignment.returnActaNumber}
                        </Link>
                      )}
                      {assignment.kind === 'Location' && !assignment.deliveryActaId && (
                        <span className="text-[11px]" style={{ color: 'var(--text-muted)' }}>
                          Sin acta · consta en la bitácora
                        </span>
                      )}
                    </div>
                  </li>
                ))}
              </ol>
            )}
          </Panel>

          <Panel title="Bitácora">
            {history.isLoading ? (
              <Loading />
            ) : (
              <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
                {history.data?.map((entry) => (
                  <li key={entry.id} className="flex flex-wrap items-baseline justify-between gap-2 px-4 py-2.5">
                    <span className="text-[13px]">{entry.description}</span>
                    <span className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
                      {formatDateTime(entry.occurredAt)}{entry.performedBy ? ` · ${entry.performedBy}` : ''}
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </Panel>
        </div>
      </div>

      {duplicating && categories.data && locationList.data && (
        <AssetDialog
          categories={categories.data}
          locations={locationList.data}
          duplicateOf={item}
          onClose={() => setDuplicating(false)}
        />
      )}

      {editing && categories.data && locationList.data && (
        <EditAssetDialog
          asset={item}
          categories={categories.data}
          locations={locationList.data}
          onClose={() => setEditing(false)}
        />
      )}

      {placing && <PlaceInServiceDialog assetId={item.id} onClose={() => setPlacing(false)} />}
      {releasing && <RemoveFromServiceDialog assignment={releasing} onClose={() => setReleasing(null)} />}
    </>
  )
}

function Row({ term, value }: { term: string; value: React.ReactNode }) {
  return (
    <div className="flex items-start justify-between gap-4 px-4 py-2.5">
      <dt className="shrink-0"><Eyebrow>{term}</Eyebrow></dt>
      <dd className="text-right text-[13px]">{value}</dd>
    </div>
  )
}

/** Refresca todo lo que cambia cuando un equipo entra o sale de servicio. */
function useCustodyRefresh() {
  const queryClient = useQueryClient()
  return () => {
    for (const key of ['asset', 'asset-assignments', 'asset-history', 'assets', 'locations']) {
      queryClient.invalidateQueries({ queryKey: [key] })
    }
  }
}

function PlaceInServiceDialog({ assetId, onClose }: { assetId: string; onClose: () => void }) {
  const refresh = useCustodyRefresh()
  const [locationId, setLocationId] = useState('')
  const [date, setDate] = useState(new Date().toISOString().slice(0, 10))
  const [notes, setNotes] = useState('')
  const [issueActa, setIssueActa] = useState(false)
  const [signatureId, setSignatureId] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const locations = useQuery({
    queryKey: ['locations'],
    queryFn: async () => (await api.get<Location[]>('/locations')).data,
  })

  const chosen = locations.data?.find((l) => l.id === locationId)

  const place = useMutation({
    mutationFn: async () =>
      api.post(`/locations/${locationId}/place-in-service`, {
        assetIds: [assetId],
        issueActa,
        date,
        notes: notes || null,
        emitterSignatureId: issueActa ? signatureId : null,
      }),
    onSuccess: () => { refresh(); onClose() },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo poner el equipo en servicio.')),
  })

  return (
    <Dialog
      title="Poner en servicio"
      subtitle="El equipo queda en uso en una ubicación de la oficina. No lo recibe nadie a título personal: responde por él el área."
      onClose={onClose}
    >
      <form className="space-y-4 px-5 py-5" onSubmit={(e) => { e.preventDefault(); setError(null); place.mutate() }}>
        <Combobox
          label="Ubicación"
          required
          value={locationId}
          onChange={setLocationId}
          placeholder="Seleccione una ubicación"
          searchPlaceholder="Sala, bodega, recepción…"
          emptyMessage="Créela en Configuración → Ubicaciones"
          options={(locations.data ?? []).map((location) => ({
            value: location.id,
            label: location.name,
            hint: location.responsibleName ?? 'Sin responsable',
          }))}
        />

        <Field label="Desde" required>
          <Input type="date" value={date} onChange={(e) => setDate(e.target.value)} required />
        </Field>

        <Field label="Notas">
          <Textarea rows={2} value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="Montado en la pared, control remoto incluido…" />
        </Field>

        <div className="rounded-sm border p-3" style={{ borderColor: 'var(--line)' }}>
          <label className="flex cursor-pointer items-start gap-2.5">
            <input
              type="checkbox"
              className="mt-0.5"
              checked={issueActa}
              disabled={!chosen?.responsibleEmployeeId}
              onChange={(e) => setIssueActa(e.target.checked)}
            />
            <span>
              <span className="block text-[13px] font-semibold">Emitir acta de entrega</span>
              <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                {chosen && !chosen.responsibleEmployeeId
                  ? `«${chosen.name}» no tiene responsable, así que no hay quién firme el acta. Asígnele uno en Configuración → Ubicaciones.`
                  : 'Opcional. La firma el responsable del área. Sin acta el movimiento queda igualmente en la bitácora del equipo.'}
              </span>
            </span>
          </label>

          {issueActa && (
            <div className="mt-3 border-t pt-3" style={{ borderColor: 'var(--line)' }}>
              <span className="eyebrow">Firma de TI como emisor</span>
              <div className="mt-1.5">
                <SignaturePicker
                  value={signatureId}
                  onChange={setSignatureId}
                  emptyHint="No hay firmas guardadas. Regístrelas en Configuración → Firmas de TI."
                />
              </div>
              {chosen?.responsibleName && (
                <p className="mt-1.5 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                  Firmará por el área {chosen.responsibleName}.
                </p>
              )}
            </div>
          )}
        </div>

        {error && <ErrorNote message={error} />}

        <div className="flex justify-end gap-2">
          <Button type="button" onClick={onClose}>Cancelar</Button>
          <Button type="submit" variant="primary" disabled={!locationId} loading={place.isPending}>
            {issueActa ? 'Poner en servicio y emitir acta' : 'Poner en servicio'}
          </Button>
        </div>
      </form>
    </Dialog>
  )
}

function RemoveFromServiceDialog({ assignment, onClose }: { assignment: Assignment; onClose: () => void }) {
  const refresh = useCustodyRefresh()
  const [condition, setCondition] = useState<AssetCondition>(assignment.conditionOnDelivery)
  const [newStatus, setNewStatus] = useState<AssetStatus>('Available')
  const [date, setDate] = useState(new Date().toISOString().slice(0, 10))
  const [notes, setNotes] = useState('')
  const [issueActa, setIssueActa] = useState(false)
  const [signatureId, setSignatureId] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const location = useQuery({
    queryKey: ['location', assignment.locationId],
    queryFn: async () => (await api.get<Location>(`/locations/${assignment.locationId}`)).data,
    enabled: Boolean(assignment.locationId),
  })

  const release = useMutation({
    mutationFn: async () =>
      api.post(`/locations/${assignment.locationId}/remove-from-service`, {
        lines: [{ assignmentId: assignment.id, conditionOnReturn: condition, newStatus }],
        issueActa,
        date,
        notes: notes || null,
        receiverSignatureId: issueActa ? signatureId : null,
      }),
    onSuccess: () => { refresh(); onClose() },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo retirar el equipo de servicio.')),
  })

  return (
    <Dialog
      title="Retirar de servicio"
      subtitle={`El equipo sale de ${assignment.locationName} y vuelve al inventario.`}
      onClose={onClose}
    >
      <form className="space-y-4 px-5 py-5" onSubmit={(e) => { e.preventDefault(); setError(null); release.mutate() }}>
        <Combobox
          label="Sale en estado"
          value={condition}
          onChange={(next) => setCondition(next as AssetCondition)}
          options={optionsFrom(assetConditionLabel)}
        />

        <Combobox
          label="Queda como"
          value={newStatus}
          onChange={(next) => setNewStatus(next as AssetStatus)}
          options={(['Available', 'InRepair', 'Retired', 'Lost'] as AssetStatus[])
            .map((value) => ({ value, label: assetStatusLabel[value] }))}
        />

        <Field label="Fecha" required>
          <Input type="date" value={date} onChange={(e) => setDate(e.target.value)} required />
        </Field>

        <Field label="Notas">
          <Textarea rows={2} value={notes} onChange={(e) => setNotes(e.target.value)} />
        </Field>

        <div className="rounded-sm border p-3" style={{ borderColor: 'var(--line)' }}>
          <label className="flex cursor-pointer items-start gap-2.5">
            <input
              type="checkbox"
              className="mt-0.5"
              checked={issueActa}
              disabled={!location.data?.responsibleEmployeeId}
              onChange={(e) => setIssueActa(e.target.checked)}
            />
            <span>
              <span className="block text-[13px] font-semibold">Emitir acta de devolución</span>
              <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                {location.data && !location.data.responsibleEmployeeId
                  ? 'La ubicación no tiene responsable, así que no hay quién firme el acta.'
                  : 'Opcional. La firma el responsable del área.'}
              </span>
            </span>
          </label>

          {issueActa && (
            <div className="mt-3 border-t pt-3" style={{ borderColor: 'var(--line)' }}>
              <span className="eyebrow">Firma de TI como receptor</span>
              <div className="mt-1.5">
                <SignaturePicker
                  value={signatureId}
                  onChange={setSignatureId}
                  emptyHint="No hay firmas guardadas. Regístrelas en Configuración → Firmas de TI."
                />
              </div>
            </div>
          )}
        </div>

        {error && <ErrorNote message={error} />}

        <div className="flex justify-end gap-2">
          <Button type="button" onClick={onClose}>Cancelar</Button>
          <Button type="submit" variant="primary" loading={release.isPending}>
            {issueActa ? 'Retirar y emitir acta' : 'Retirar de servicio'}
          </Button>
        </div>
      </form>
    </Dialog>
  )
}

function Dialog({ title, subtitle, children, onClose }: {
  title: string
  subtitle: string
  children: React.ReactNode
  onClose: () => void
}) {
  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10" onClick={onClose}>
      <div className="panel w-full max-w-lg" style={{ background: 'var(--panel)' }} onClick={(e) => e.stopPropagation()}>
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">{title}</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>{subtitle}</p>
        </header>
        {children}
      </div>
    </div>
  )
}

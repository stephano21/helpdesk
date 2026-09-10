import { Link, useParams } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { ArrowLeft, FileText } from 'lucide-react'
import { api } from '../lib/api'
import type { Asset, AssetHistoryEntry, Assignment } from '../lib/types'
import {
  assetConditionLabel, assetStatusLabel, assignmentStatusLabel, formatDate, formatDateTime, formatMoney,
} from '../lib/format'
import { Badge, Button, Eyebrow, Loading, PageHeader, Panel, Tag } from '../components/ui'

export default function AssetDetailPage() {
  const { id = '' } = useParams()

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
            <Badge tone={item.status === 'Assigned' ? 'brand' : item.status === 'Available' ? 'good' : 'warning'}>
              {assetStatusLabel[item.status]}
            </Badge>
          </>
        }
      />

      <div className="grid gap-4 lg:grid-cols-[340px_1fr]">
        <div className="space-y-4">
          <Panel title="Ficha">
            <dl className="divide-y" style={{ borderColor: 'var(--line)' }}>
              <Row term="Serie" value={item.serialNumber ? <Tag quiet>{item.serialNumber}</Tag> : '—'} />
              <Row term="Características" value={item.characteristics ?? '—'} />
              <Row term="Almacenamiento" value={item.storage ?? '—'} />
              <Row term="Condición" value={assetConditionLabel[item.condition]} />
              <Row term="Ubicación" value={item.location ?? '—'} />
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
          */}
          <Panel
            title="Cadena de custodia"
            action={
              item.status === 'Available'
                ? <Link to={`/actas/nueva?tipo=entrega&equipo=${item.id}`}><Button variant="primary">Entregar equipo</Button></Link>
                : item.currentAssignment
                  ? <Link to={`/actas/nueva?tipo=devolucion&empleado=${item.currentAssignment.employeeId}`}><Button>Registrar devolución</Button></Link>
                  : null
            }
          >
            {assignments.isLoading ? (
              <Loading />
            ) : (assignments.data?.length ?? 0) === 0 ? (
              <p className="px-4 py-8 text-center text-[13px]" style={{ color: 'var(--text-muted)' }}>
                Este equipo nunca ha sido entregado. Al hacerlo se abrirá el primer eslabón de su cadena.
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
                      <Link to={`/personas/${assignment.employeeId}`} className="text-[14px] font-bold hover:underline">
                        {assignment.employeeName}
                      </Link>
                      <Badge tone={assignment.status === 'Active' ? 'brand' : 'neutral'}>
                        {assignmentStatusLabel[assignment.status]}
                      </Badge>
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

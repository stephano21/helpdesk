import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { ArrowRight, FileSignature, Plus } from 'lucide-react'
import { api } from '../lib/api'
import type { DashboardSummary } from '../lib/types'
import {
  actaTypeLabel, formatDate, formatMoney, relativeTime, slaState,
  ticketPriorityLabel, ticketStatusLabel,
} from '../lib/format'
import { Badge, Button, EmptyState, Eyebrow, Loading, Panel, PageHeader, Tag } from '../components/ui'

export default function DashboardPage() {
  const { data, isLoading } = useQuery({
    queryKey: ['dashboard'],
    queryFn: async () => (await api.get<DashboardSummary>('/dashboard')).data,
  })

  if (isLoading || !data) return <Loading />

  return (
    <>
      <PageHeader
        eyebrow="Resumen"
        title="Tablero"
        description="Qué equipos están en manos de quién y qué está pendiente en soporte."
        actions={
          <>
            <Link to="/actas/nueva"><Button variant="secondary"><FileSignature size={14} /> Nueva acta</Button></Link>
            <Link to="/tickets/nuevo"><Button variant="primary"><Plus size={14} /> Nuevo ticket</Button></Link>
          </>
        }
      />

      {/* Cifras sueltas: no son un gráfico, son mosaicos de dato. */}
      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
        <StatTile
          label="Equipos en inventario"
          value={data.assets.total}
          note={`${data.assets.assigned} asignados · ${data.assets.inService} en servicio · ${data.assets.available} disponibles`}
        />
        <StatTile label="Valor de compra" value={formatMoney(data.assets.totalValue)} note={`${data.assets.inRepair} en reparación · ${data.assets.retired} de baja`} />
        <StatTile label="Tickets sin cerrar" value={data.tickets.open + data.tickets.new + data.tickets.pending} note={`${data.tickets.new} nuevos · ${data.tickets.pending} en espera`} />
        <StatTile
          label="SLA incumplido"
          value={data.tickets.breached}
          note={`Resolución promedio ${data.tickets.avgResolutionHours} h`}
          tone={data.tickets.breached > 0 ? 'critical' : 'good'}
        />
      </div>

      <div className="mt-4 grid gap-4 lg:grid-cols-2">
        <RankPanel title="Equipos por tipo" rows={data.assetsByCategory} emptyLabel="Aún no hay equipos registrados." />
        <RankPanel title="Tickets abiertos por categoría" rows={data.ticketsByCategory} emptyLabel="No hay tickets abiertos." />
      </div>

      {data.overdueAssignments.length > 0 && (
        <Panel title="Devoluciones vencidas" className="mt-4">
          <div className="overflow-x-auto">
            <table className="grid-table">
              <thead>
                <tr>
                  <th>Equipo</th><th>En poder de</th><th>Debía volver</th><th>Retraso</th>
                </tr>
              </thead>
              <tbody>
                {data.overdueAssignments.map((row) => (
                  <tr key={row.assignmentId}>
                    <td><Tag>{row.assetTag}</Tag><span className="ml-2">{row.assetName}</span></td>
                    <td>{row.custodianName}</td>
                    <td>{formatDate(row.expectedReturnAt)}</td>
                    <td><Badge tone="warning" withIcon>{row.daysOverdue} días</Badge></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Panel>
      )}

      <div className="mt-4 grid gap-4 lg:grid-cols-2">
        <Panel
          title="Últimos tickets"
          action={<Link to="/tickets" className="flex items-center gap-1 text-[12px] font-semibold" style={{ color: 'var(--brand)' }}>Ver todos <ArrowRight size={13} /></Link>}
        >
          {data.recentTickets.length === 0 ? (
            <EmptyState title="Sin tickets todavía" description="Cuando llegue el primero por el portal, correo o chat, aparecerá aquí." />
          ) : (
            <ul>
              {data.recentTickets.map((ticket) => {
                const sla = slaState(ticket)
                return (
                  <li key={ticket.id} className="border-b last:border-0" style={{ borderColor: 'var(--line)' }}>
                    <Link to={`/tickets/${ticket.id}`} className="block px-4 py-3 transition-colors hover:bg-[color-mix(in_oklab,var(--brand)_5%,transparent)]">
                      <div className="flex items-center justify-between gap-3">
                        <Tag>{ticket.number}</Tag>
                        <Badge tone={sla.tone === 'good' ? 'neutral' : sla.tone} withIcon={sla.tone !== 'neutral'}>{sla.label}</Badge>
                      </div>
                      <p className="mt-1 truncate text-[13px] font-semibold">{ticket.subject}</p>
                      <p className="mt-0.5 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                        {ticketStatusLabel[ticket.status]} · {ticketPriorityLabel[ticket.priority]} · {ticket.requesterName} · {relativeTime(ticket.createdAt)}
                      </p>
                    </Link>
                  </li>
                )
              })}
            </ul>
          )}
        </Panel>

        <Panel
          title="Últimas actas"
          action={<Link to="/actas" className="flex items-center gap-1 text-[12px] font-semibold" style={{ color: 'var(--brand)' }}>Ver todas <ArrowRight size={13} /></Link>}
        >
          {data.recentActas.length === 0 ? (
            <EmptyState
              title="Todavía no se emite ninguna acta"
              description="Al entregar un equipo se genera el acta numerada y su PDF."
              action={<Link to="/actas/nueva"><Button variant="primary">Emitir la primera acta</Button></Link>}
            />
          ) : (
            <ul>
              {data.recentActas.map((acta) => (
                <li key={acta.id} className="border-b last:border-0" style={{ borderColor: 'var(--line)' }}>
                  <Link to={`/actas/${acta.id}`} className="block px-4 py-3 transition-colors hover:bg-[color-mix(in_oklab,var(--brand)_5%,transparent)]">
                    <div className="flex items-center justify-between gap-3">
                      <Tag>{acta.number}</Tag>
                      <Badge tone={acta.status === 'Signed' ? 'good' : acta.status === 'Voided' ? 'critical' : 'neutral'}>
                        {actaTypeLabel[acta.type]}
                      </Badge>
                    </div>
                    <p className="mt-1 truncate text-[13px] font-semibold">
                      {acta.type === 'Delivery' ? acta.receiverName : acta.emitterName}
                    </p>
                    <p className="mt-0.5 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                      {acta.itemCount} equipo(s) · {formatDate(acta.actaDate)}
                    </p>
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </Panel>
      </div>
    </>
  )
}

function StatTile({ label, value, note, tone = 'neutral' }: {
  label: string
  value: number | string
  note?: string
  tone?: 'neutral' | 'good' | 'critical'
}) {
  const valueColor =
    tone === 'critical' ? 'var(--color-alert)' : tone === 'good' ? 'var(--color-ok)' : 'var(--text)'

  return (
    <div className="panel px-4 py-3.5">
      <Eyebrow>{label}</Eyebrow>
      <p className="mt-1.5 font-display text-[30px] font-extrabold leading-none tabular-nums" style={{ color: valueColor }}>
        {value}
      </p>
      {note && <p className="mt-1.5 text-[12px]" style={{ color: 'var(--text-muted)' }}>{note}</p>}
    </div>
  )
}

/** Magnitud comparada dentro de una misma categoría: un solo tono, barras finas ancladas a la izquierda. */
function RankPanel({ title, rows, emptyLabel }: {
  title: string
  rows: { name: string; count: number }[]
  emptyLabel: string
}) {
  const max = Math.max(1, ...rows.map((row) => row.count))

  return (
    <Panel title={title}>
      {rows.length === 0 ? (
        <p className="px-4 py-8 text-center text-[13px]" style={{ color: 'var(--text-muted)' }}>{emptyLabel}</p>
      ) : (
        <ul className="space-y-2.5 px-4 py-4">
          {rows.slice(0, 8).map((row) => (
            <li key={row.name}>
              <div className="flex items-baseline justify-between gap-3 text-[13px]">
                <span className="truncate">{row.name}</span>
                <span className="font-mono text-[12px] tabular-nums" style={{ color: 'var(--text-muted)' }}>{row.count}</span>
              </div>
              <div className="mt-1 h-2 w-full rounded-sm" style={{ background: 'color-mix(in oklab, var(--brand) 8%, transparent)' }}>
                <div className="rank-bar" style={{ width: `${Math.max(3, (row.count / max) * 100)}%` }} />
              </div>
            </li>
          ))}
        </ul>
      )}
    </Panel>
  )
}

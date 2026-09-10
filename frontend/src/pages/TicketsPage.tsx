import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { Plus, Search } from 'lucide-react'
import { api } from '../lib/api'
import type { Paged, TicketCategory, TicketListItem, TicketPriority } from '../lib/types'
import {
  relativeTime, slaState, ticketPriorityLabel, ticketSourceLabel, ticketStatusLabel,
} from '../lib/format'
import { Badge, Button, EmptyState, Input, Loading, PageHeader, Panel, Tag } from '../components/ui'
import { Combobox, optionsFrom } from '../components/Combobox'

const priorityTone: Record<TicketPriority, 'neutral' | 'warning' | 'critical'> = {
  Low: 'neutral', Medium: 'neutral', High: 'warning', Critical: 'critical',
}

export default function TicketsPage() {
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState('')
  const [priority, setPriority] = useState('')
  const [categoryId, setCategoryId] = useState('')
  const [mine, setMine] = useState(false)
  const [page, setPage] = useState(1)

  const categories = useQuery({
    queryKey: ['ticket-categories'],
    queryFn: async () => (await api.get<TicketCategory[]>('/ticket-categories')).data,
  })

  const tickets = useQuery({
    queryKey: ['tickets', search, status, priority, categoryId, mine, page],
    queryFn: async () =>
      (await api.get<Paged<TicketListItem>>('/tickets', {
        params: {
          search: search || undefined,
          status: status || undefined,
          priority: priority || undefined,
          categoryId: categoryId || undefined,
          mine: mine || undefined,
          onlyOpen: status ? undefined : true,
          page,
          pageSize: 25,
        },
      })).data,
  })

  function resetPage<T>(setter: (value: T) => void) {
    return (value: T) => { setter(value); setPage(1) }
  }

  return (
    <>
      <PageHeader
        eyebrow="Mesa de ayuda"
        title="Tickets"
        description="Todo lo que entra por el portal, el correo, la API o el chat llega a esta única cola."
        actions={<Link to="/tickets/nuevo"><Button variant="primary"><Plus size={14} /> Nuevo ticket</Button></Link>}
      />

      <div className="mb-4 flex flex-wrap items-center gap-2">
        <div className="relative min-w-[220px] flex-1">
          <Search size={15} className="absolute left-2.5 top-1/2 -translate-y-1/2" style={{ color: 'var(--text-muted)' }} aria-hidden />
          <Input
            placeholder="N.º, asunto o solicitante"
            value={search}
            onChange={(e) => resetPage(setSearch)(e.target.value)}
            style={{ paddingLeft: 30 }}
            aria-label="Buscar tickets"
          />
        </div>

        <Combobox
          srLabel="Filtrar por estado"
          className="w-[170px]"
          value={status}
          onChange={resetPage(setStatus)}
          options={[{ value: '', label: 'Sin cerrar' }, ...optionsFrom(ticketStatusLabel)]}
        />

        <Combobox
          srLabel="Filtrar por prioridad"
          className="w-[160px]"
          value={priority}
          onChange={resetPage(setPriority)}
          options={[{ value: '', label: 'Toda prioridad' }, ...optionsFrom(ticketPriorityLabel)]}
        />

        <Combobox
          srLabel="Filtrar por categoría"
          className="w-[200px]"
          value={categoryId}
          onChange={resetPage(setCategoryId)}
          options={[
            { value: '', label: 'Toda categoría' },
            ...(categories.data ?? []).map((category) => ({
              value: category.id,
              label: category.name,
              color: category.color ?? undefined,
            })),
          ]}
        />

        <label className="flex items-center gap-2 text-[13px]">
          <input type="checkbox" checked={mine} onChange={(e) => resetPage(setMine)(e.target.checked)} />
          Sólo los míos
        </label>
      </div>

      <Panel>
        {tickets.isLoading ? (
          <Loading />
        ) : !tickets.data || tickets.data.items.length === 0 ? (
          <EmptyState
            title="No hay tickets que coincidan"
            description="Cambie los filtros o cree uno manualmente desde aquí."
            action={<Link to="/tickets/nuevo"><Button variant="primary">Nuevo ticket</Button></Link>}
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="grid-table">
              <thead>
                <tr>
                  <th>N.º</th><th>Asunto</th><th>Solicitante</th><th>Categoría</th>
                  <th>Prioridad</th><th>Estado</th><th>SLA</th><th>Responsable</th><th>Creado</th>
                </tr>
              </thead>
              <tbody>
                {tickets.data.items.map((ticket) => {
                  const sla = slaState(ticket)
                  return (
                    <tr key={ticket.id}>
                      <td><Link to={`/tickets/${ticket.id}`}><Tag>{ticket.number}</Tag></Link></td>
                      <td className="max-w-[280px]">
                        <Link to={`/tickets/${ticket.id}`} className="block truncate font-semibold hover:underline">{ticket.subject}</Link>
                        <span className="text-[11px]" style={{ color: 'var(--text-muted)' }}>
                          {ticketSourceLabel[ticket.source]}{ticket.assetTag ? ` · ${ticket.assetTag}` : ''}
                        </span>
                      </td>
                      <td>{ticket.requesterName}</td>
                      <td>{ticket.categoryName ?? '—'}</td>
                      <td><Badge tone={priorityTone[ticket.priority]}>{ticketPriorityLabel[ticket.priority]}</Badge></td>
                      <td>{ticketStatusLabel[ticket.status]}</td>
                      <td><Badge tone={sla.tone === 'good' ? 'neutral' : sla.tone} withIcon={sla.tone !== 'neutral' && sla.tone !== 'good'}>{sla.label}</Badge></td>
                      <td>{ticket.assignedToName ?? <span style={{ color: 'var(--text-muted)' }}>Sin asignar</span>}</td>
                      <td style={{ color: 'var(--text-muted)' }}>{relativeTime(ticket.createdAt)}</td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
      </Panel>

      {tickets.data && tickets.data.totalPages > 1 && (
        <nav className="mt-3 flex items-center justify-between text-[13px]">
          <span style={{ color: 'var(--text-muted)' }}>
            {tickets.data.total} tickets · página {tickets.data.page} de {tickets.data.totalPages}
          </span>
          <div className="flex gap-2">
            <Button onClick={() => setPage((p) => Math.max(1, p - 1))} disabled={page <= 1}>Anterior</Button>
            <Button onClick={() => setPage((p) => p + 1)} disabled={page >= tickets.data.totalPages}>Siguiente</Button>
          </div>
        </nav>
      )}
    </>
  )
}

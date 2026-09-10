import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { Plus } from 'lucide-react'
import { api } from '../lib/api'
import type { Paged, TicketListItem } from '../lib/types'
import { relativeTime, ticketPriorityLabel, ticketStatusLabel } from '../lib/format'
import { Badge, Button, EmptyState, Loading, PageHeader, Panel, Tag } from '../components/ui'
import { useAuth } from '../lib/auth'

/** Portal de autoservicio: lo que ve un empleado sin permisos de soporte. */
export default function MyDeskPage() {
  const { session } = useAuth()

  const tickets = useQuery({
    queryKey: ['my-tickets'],
    queryFn: async () => (await api.get<Paged<TicketListItem>>('/tickets', { params: { pageSize: 50 } })).data,
  })

  return (
    <>
      <PageHeader
        eyebrow="Portal"
        title={`Hola, ${session?.user.fullName.split(' ')[0] ?? ''}`}
        description="Aquí puede pedir ayuda a soporte y seguir el avance de sus solicitudes."
        actions={<Link to="/tickets/nuevo"><Button variant="primary"><Plus size={14} /> Pedir ayuda</Button></Link>}
      />

      <Panel title="Mis solicitudes">
        {tickets.isLoading ? (
          <Loading />
        ) : !tickets.data || tickets.data.items.length === 0 ? (
          <EmptyState
            title="Todavía no ha pedido ayuda"
            description="Cuando algo no funcione, cree una solicitud y el equipo de soporte la recibirá al instante."
            action={<Link to="/tickets/nuevo"><Button variant="primary">Pedir ayuda</Button></Link>}
          />
        ) : (
          <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
            {tickets.data.items.map((ticket) => (
              <li key={ticket.id}>
                <Link to={`/tickets/${ticket.id}`} className="block px-4 py-3 hover:bg-[color-mix(in_oklab,var(--brand)_5%,transparent)]">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <span className="flex items-center gap-3">
                      <Tag>{ticket.number}</Tag>
                      <span className="text-[13px] font-semibold">{ticket.subject}</span>
                    </span>
                    <Badge tone={ticket.status === 'Resolved' || ticket.status === 'Closed' ? 'good' : 'brand'}>
                      {ticketStatusLabel[ticket.status]}
                    </Badge>
                  </div>
                  <p className="mt-1 text-[12px]" style={{ color: 'var(--text-muted)' }}>
                    {ticketPriorityLabel[ticket.priority]} · creada {relativeTime(ticket.createdAt)}
                    {ticket.assignedToName && ` · atiende ${ticket.assignedToName}`}
                  </p>
                </Link>
              </li>
            ))}
          </ul>
        )}
      </Panel>
    </>
  )
}

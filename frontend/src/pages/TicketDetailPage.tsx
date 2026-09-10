import { useRef, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, Lock, Paperclip, Send } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type { Technician, Ticket, TicketStatus } from '../lib/types'
import {
  formatDateTime, relativeTime, slaState, ticketPriorityLabel, ticketSourceLabel, ticketStatusLabel,
} from '../lib/format'
import { Badge, Button, ErrorNote, Eyebrow, Loading, PageHeader, Panel, Tag, Textarea } from '../components/ui'
import { Combobox } from '../components/Combobox'
import { useAuth } from '../lib/auth'

const flow: TicketStatus[] = ['New', 'Open', 'Pending', 'OnHold', 'Resolved', 'Closed', 'Cancelled']

export default function TicketDetailPage() {
  const { id = '' } = useParams()
  const queryClient = useQueryClient()
  const { isTechnician } = useAuth()
  const fileInput = useRef<HTMLInputElement>(null)
  const [body, setBody] = useState('')
  const [isInternal, setIsInternal] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const ticket = useQuery({
    queryKey: ['ticket', id],
    queryFn: async () => (await api.get<Ticket>(`/tickets/${id}`)).data,
  })

  const technicians = useQuery({
    queryKey: ['technicians'],
    queryFn: async () => (await api.get<Technician[]>('/users/technicians')).data,
    enabled: isTechnician,
  })

  const invalidate = () => queryClient.invalidateQueries({ queryKey: ['ticket', id] })

  const comment = useMutation({
    mutationFn: async () => api.post(`/tickets/${id}/comments`, { body, isInternal }),
    onSuccess: () => { setBody(''); setIsInternal(false); invalidate() },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo publicar la respuesta.')),
  })

  const changeStatus = useMutation({
    mutationFn: async (status: TicketStatus) => api.post(`/tickets/${id}/status`, { status }),
    onSuccess: invalidate,
    onError: (cause) => setError(errorMessage(cause, 'No se pudo cambiar el estado.')),
  })

  const assign = useMutation({
    mutationFn: async (userId: string) => api.post(`/tickets/${id}/assign`, { userId: userId || null }),
    onSuccess: invalidate,
    onError: (cause) => setError(errorMessage(cause, 'No se pudo asignar el ticket.')),
  })

  const upload = useMutation({
    mutationFn: async (file: File) => {
      const data = new FormData()
      data.append('file', file)
      return api.post(`/tickets/${id}/attachments`, data, { headers: { 'Content-Type': 'multipart/form-data' } })
    },
    onSuccess: invalidate,
    onError: (cause) => setError(errorMessage(cause, 'No se pudo adjuntar el archivo.')),
  })

  if (ticket.isLoading || !ticket.data) return <Loading />
  const item = ticket.data
  const sla = slaState(item)

  async function downloadAttachment(attachmentId: string, fileName: string) {
    const response = await api.get(`/tickets/attachments/${attachmentId}`, { responseType: 'blob' })
    const url = URL.createObjectURL(response.data as Blob)
    const link = document.createElement('a')
    link.href = url
    link.download = fileName
    link.click()
    URL.revokeObjectURL(url)
  }

  return (
    <>
      <Link to="/tickets" className="mb-4 inline-flex items-center gap-1.5 text-[13px]" style={{ color: 'var(--text-muted)' }}>
        <ArrowLeft size={14} /> Tickets
      </Link>

      <PageHeader
        eyebrow={`${ticketSourceLabel[item.source]} · ${relativeTime(item.createdAt)}`}
        title={item.subject}
        actions={
          <>
            <Tag>{item.number}</Tag>
            <Badge tone={sla.tone === 'good' ? 'neutral' : sla.tone} withIcon={sla.tone !== 'neutral' && sla.tone !== 'good'}>{sla.label}</Badge>
          </>
        }
      />

      {error && <div className="mb-4"><ErrorNote message={error} /></div>}

      <div className="grid gap-4 lg:grid-cols-[1fr_300px]">
        <div className="space-y-4">
          <Panel title="Descripción">
            <p className="px-4 py-3 text-[13px] leading-relaxed whitespace-pre-wrap">{item.description}</p>
            {item.attachments.length > 0 && (
              <ul className="flex flex-wrap gap-2 border-t px-4 py-3" style={{ borderColor: 'var(--line)' }}>
                {item.attachments.map((attachment) => (
                  <li key={attachment.id}>
                    <button
                      type="button"
                      onClick={() => downloadAttachment(attachment.id, attachment.fileName)}
                      className="inline-flex items-center gap-1.5 rounded-sm border px-2 py-1 text-[12px]"
                      style={{ borderColor: 'var(--line)' }}
                    >
                      <Paperclip size={12} /> {attachment.fileName}
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </Panel>

          <Panel title={`Conversación (${item.comments.length})`}>
            {item.comments.length === 0 ? (
              <p className="px-4 py-8 text-center text-[13px]" style={{ color: 'var(--text-muted)' }}>
                Todavía no hay respuestas.
              </p>
            ) : (
              <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
                {item.comments.map((entry) => (
                  <li
                    key={entry.id}
                    className="px-4 py-3"
                    style={entry.isInternal ? { background: 'color-mix(in oklab, var(--color-signal) 6%, transparent)' } : undefined}
                  >
                    <div className="flex flex-wrap items-center gap-2">
                      <span className="text-[13px] font-bold">{entry.authorName}</span>
                      {entry.isInternal && <Badge tone="warning"><Lock size={10} /> Nota interna</Badge>}
                      <span className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
                        {ticketSourceLabel[entry.source]} · {formatDateTime(entry.createdAt)}
                      </span>
                    </div>
                    <p className="mt-1.5 text-[13px] leading-relaxed whitespace-pre-wrap">{entry.body}</p>
                    {entry.attachments.length > 0 && (
                      <ul className="mt-2 flex flex-wrap gap-2">
                        {entry.attachments.map((attachment) => (
                          <li key={attachment.id}>
                            <button
                              type="button"
                              onClick={() => downloadAttachment(attachment.id, attachment.fileName)}
                              className="inline-flex items-center gap-1.5 rounded-sm border px-2 py-1 text-[12px]"
                              style={{ borderColor: 'var(--line)' }}
                            >
                              <Paperclip size={12} /> {attachment.fileName}
                            </button>
                          </li>
                        ))}
                      </ul>
                    )}
                  </li>
                ))}
              </ul>
            )}

            <form
              className="border-t px-4 py-4"
              style={{ borderColor: 'var(--line)' }}
              onSubmit={(e) => { e.preventDefault(); setError(null); comment.mutate() }}
            >
              <Textarea
                rows={3}
                value={body}
                onChange={(e) => setBody(e.target.value)}
                placeholder={isInternal ? 'Nota visible sólo para el equipo de soporte' : 'Respuesta para el solicitante'}
                required
              />
              <div className="mt-2 flex flex-wrap items-center justify-between gap-2">
                {isTechnician ? (
                  <label className="flex items-center gap-2 text-[13px]">
                    <input type="checkbox" checked={isInternal} onChange={(e) => setIsInternal(e.target.checked)} />
                    Nota interna
                  </label>
                ) : <span />}

                <div className="flex gap-2">
                  <input
                    ref={fileInput}
                    type="file"
                    className="hidden"
                    onChange={(e) => {
                      const file = e.target.files?.[0]
                      if (file) upload.mutate(file)
                      e.target.value = ''
                    }}
                  />
                  <Button type="button" onClick={() => fileInput.current?.click()} loading={upload.isPending}>
                    <Paperclip size={14} /> Adjuntar
                  </Button>
                  <Button type="submit" variant="primary" loading={comment.isPending} disabled={body.trim().length === 0}>
                    <Send size={14} /> Responder
                  </Button>
                </div>
              </div>
            </form>
          </Panel>

          {isTechnician && item.events.length > 0 && (
            <Panel title="Historial">
              <ul className="divide-y" style={{ borderColor: 'var(--line)' }}>
                {item.events.map((event) => (
                  <li key={event.id} className="flex flex-wrap items-baseline justify-between gap-2 px-4 py-2">
                    <span className="text-[13px]">{event.description}</span>
                    <span className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
                      {formatDateTime(event.createdAt)}{event.performedBy ? ` · ${event.performedBy}` : ''}
                    </span>
                  </li>
                ))}
              </ul>
            </Panel>
          )}
        </div>

        <div className="space-y-4">
          <Panel title="Estado">
            <div className="space-y-4 px-4 py-4">
              {isTechnician ? (
                <>
                  <Combobox
                    label="Estado"
                    value={item.status}
                    onChange={(next) => changeStatus.mutate(next as TicketStatus)}
                    options={flow.map((status) => ({ value: status, label: ticketStatusLabel[status] }))}
                  />

                  <Combobox
                    label="Responsable"
                    value={item.assignedToUserId ?? ''}
                    onChange={(next) => assign.mutate(next)}
                    options={[
                      { value: '', label: 'Sin asignar' },
                      ...(technicians.data ?? []).map((technician) => ({
                        value: technician.id,
                        label: technician.fullName,
                        hint: technician.email,
                      })),
                    ]}
                  />
                </>
              ) : (
                <div>
                  <Eyebrow>Estado</Eyebrow>
                  <p className="mt-1 text-[14px] font-bold">{ticketStatusLabel[item.status]}</p>
                </div>
              )}
            </div>
          </Panel>

          <Panel title="Detalles">
            <dl className="divide-y" style={{ borderColor: 'var(--line)' }}>
              <Row term="Prioridad" value={ticketPriorityLabel[item.priority]} />
              <Row term="Categoría" value={item.categoryName ?? '—'} />
              <Row term="Solicitante" value={
                item.requesterEmployeeId
                  ? <Link to={`/personas/${item.requesterEmployeeId}`} style={{ color: 'var(--brand)' }}>{item.requesterName}</Link>
                  : item.requesterName
              } />
              <Row term="Correo" value={item.requesterEmail ?? '—'} />
              {item.assetId && (
                <Row term="Equipo" value={<Link to={`/equipos/${item.assetId}`}><Tag>{item.assetTag}</Tag></Link>} />
              )}
              <Row term="Primera respuesta" value={
                item.firstRespondedAt ? formatDateTime(item.firstRespondedAt)
                : item.firstResponseDueAt ? `Vence ${relativeTime(item.firstResponseDueAt)}` : '—'
              } />
              <Row term="Resolución" value={
                item.resolvedAt ? formatDateTime(item.resolvedAt)
                : item.resolutionDueAt ? `Vence ${relativeTime(item.resolutionDueAt)}` : '—'
              } />
              <Row term="Creado" value={formatDateTime(item.createdAt)} />
            </dl>
          </Panel>
        </div>
      </div>
    </>
  )
}

function Row({ term, value }: { term: string; value: React.ReactNode }) {
  return (
    <div className="flex items-start justify-between gap-4 px-4 py-2.5">
      <dt><Eyebrow>{term}</Eyebrow></dt>
      <dd className="text-right text-[13px]">{value}</dd>
    </div>
  )
}

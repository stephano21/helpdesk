import { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { useMutation, useQuery } from '@tanstack/react-query'
import { ArrowLeft } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type { Asset, Employee, Paged, TicketCategory, Technician } from '../lib/types'
import { ticketPriorityLabel } from '../lib/format'
import { Button, ErrorNote, Field, Input, PageHeader, Panel, Textarea } from '../components/ui'
import { Combobox, optionsFrom } from '../components/Combobox'
import { useAuth } from '../lib/auth'

export default function NewTicketPage() {
  const navigate = useNavigate()
  const { isTechnician } = useAuth()
  const [form, setForm] = useState({
    subject: '', description: '', priority: 'Medium', categoryId: '',
    requesterEmployeeId: '', assignedToUserId: '', assetId: '',
  })
  const [error, setError] = useState<string | null>(null)

  const categories = useQuery({
    queryKey: ['ticket-categories'],
    queryFn: async () => (await api.get<TicketCategory[]>('/ticket-categories')).data,
  })

  const employees = useQuery({
    queryKey: ['employees-all'],
    queryFn: async () => (await api.get<Paged<Employee>>('/employees', { params: { pageSize: 200 } })).data.items,
    enabled: isTechnician,
  })

  const technicians = useQuery({
    queryKey: ['technicians'],
    queryFn: async () => (await api.get<Technician[]>('/users/technicians')).data,
    enabled: isTechnician,
  })

  const assets = useQuery({
    queryKey: ['assets-for-ticket', form.requesterEmployeeId],
    queryFn: async () =>
      (await api.get<Paged<Asset>>('/assets', {
        params: { employeeId: form.requesterEmployeeId || undefined, pageSize: 100 },
      })).data.items,
    enabled: isTechnician,
  })

  const create = useMutation({
    mutationFn: async () => {
      const { data } = await api.post<{ id: string }>('/tickets', {
        subject: form.subject,
        description: form.description,
        priority: form.priority,
        categoryId: form.categoryId || null,
        requesterEmployeeId: form.requesterEmployeeId || null,
        assignedToUserId: form.assignedToUserId || null,
        assetId: form.assetId || null,
      })
      return data
    },
    onSuccess: (data) => navigate(`/tickets/${data.id}`),
    onError: (cause) => setError(errorMessage(cause, 'No se pudo crear el ticket.')),
  })

  return (
    <>
      <Link to="/tickets" className="mb-4 inline-flex items-center gap-1.5 text-[13px]" style={{ color: 'var(--text-muted)' }}>
        <ArrowLeft size={14} /> Tickets
      </Link>

      <PageHeader
        eyebrow="Mesa de ayuda"
        title="Nuevo ticket"
        description="Describa el problema como lo contaría la persona afectada; el número se asigna al guardar."
      />

      <form onSubmit={(e) => { e.preventDefault(); setError(null); create.mutate() }} className="max-w-3xl">
        <Panel>
          <div className="grid gap-4 px-5 py-5 sm:grid-cols-2">
            <div className="sm:col-span-2">
              <Field label="Asunto" required>
                <Input
                  value={form.subject}
                  onChange={(e) => setForm({ ...form, subject: e.target.value })}
                  required
                  maxLength={250}
                  placeholder="La laptop no enciende después de la actualización"
                />
              </Field>
            </div>

            <div className="sm:col-span-2">
              <Field label="Descripción" required hint="Qué pasó, desde cuándo y qué se intentó.">
                <Textarea rows={6} value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} required />
              </Field>
            </div>

            <Combobox
              label="Categoría"
              value={form.categoryId}
              onChange={(next) => setForm({ ...form, categoryId: next })}
              options={[
                { value: '', label: 'Sin categoría' },
                ...(categories.data ?? []).map((category) => ({
                  value: category.id,
                  label: category.name,
                  color: category.color ?? undefined,
                })),
              ]}
            />

            <Combobox
              label="Prioridad"
              value={form.priority}
              onChange={(next) => setForm({ ...form, priority: next })}
              options={optionsFrom(ticketPriorityLabel)}
            />

            {isTechnician && (
              <>
                <Combobox
                  label="Solicitante"
                  value={form.requesterEmployeeId}
                  onChange={(next) => setForm({ ...form, requesterEmployeeId: next, assetId: '' })}
                  searchPlaceholder="Nombre, cargo o área…"
                  emptyMessage="Ninguna persona coincide"
                  options={[
                    { value: '', label: 'Sin especificar' },
                    ...(employees.data ?? []).map((employee) => ({
                      value: employee.id,
                      label: employee.fullName,
                      hint: [employee.position, employee.department].filter(Boolean).join(' · ') || undefined,
                    })),
                  ]}
                />

                <Combobox
                  label="Responsable"
                  value={form.assignedToUserId}
                  onChange={(next) => setForm({ ...form, assignedToUserId: next })}
                  options={[
                    { value: '', label: 'Sin asignar' },
                    ...(technicians.data ?? []).map((technician) => ({
                      value: technician.id,
                      label: technician.fullName,
                      hint: technician.email,
                    })),
                  ]}
                />

                <div className="sm:col-span-2">
                  <Combobox
                    label="Equipo afectado"
                    hint="Al elegir un solicitante se listan primero los equipos que tiene."
                    value={form.assetId}
                    onChange={(next) => setForm({ ...form, assetId: next })}
                    searchPlaceholder="Etiqueta, nombre o serie…"
                    emptyMessage="Ningún equipo coincide"
                    options={[
                      { value: '', label: 'Ninguno' },
                      ...(assets.data ?? []).map((asset) => ({
                        value: asset.id,
                        label: `${asset.assetTag} — ${asset.name}`,
                        hint: [asset.categoryName, asset.serialNumber].filter(Boolean).join(' · ') || undefined,
                      })),
                    ]}
                  />
                </div>
              </>
            )}

            {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

            <div className="flex justify-end gap-2 sm:col-span-2">
              <Link to="/tickets"><Button type="button">Cancelar</Button></Link>
              <Button type="submit" variant="primary" loading={create.isPending}>Crear ticket</Button>
            </div>
          </div>
        </Panel>
      </form>
    </>
  )
}

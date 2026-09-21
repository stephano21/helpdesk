import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Pencil, Plus, Trash2 } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type { Employee, Location, LocationKind, Paged } from '../lib/types'
import { locationKindLabel } from '../lib/format'
import { Badge, Button, ErrorNote, Field, Input, Loading, Textarea } from './ui'
import { Combobox, optionsFrom } from './Combobox'
import { TablePager, useClientPaging } from './TablePager'

interface LocationForm {
  name: string
  kind: LocationKind
  description: string
  responsibleEmployeeId: string
  isActive: boolean
}

const emptyForm: LocationForm = {
  name: '', kind: 'Office', description: '', responsibleEmployeeId: '', isActive: true,
}

/**
 * Ubicaciones de la oficina: los sitios donde un equipo queda en servicio sin que nadie lo reciba
 * a título personal. Se administran aquí porque son un catálogo del sitio, como los tipos de
 * equipo; poner y quitar equipos de ellas se hace desde la ficha del equipo.
 */
export function LocationManager() {
  const queryClient = useQueryClient()
  const [editing, setEditing] = useState<Location | null>(null)
  const [creating, setCreating] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const locations = useQuery({
    queryKey: ['locations', 'all'],
    queryFn: async () =>
      (await api.get<Location[]>('/locations', { params: { includeInactive: true } })).data,
  })

  // Las ubicaciones llegan enteras de la API; la paginación es de navegador.
  const paging = useClientPaging(locations.data)

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ['locations'] })
    queryClient.invalidateQueries({ queryKey: ['assets'] })
  }

  const remove = useMutation({
    mutationFn: async (location: Location) => api.delete(`/locations/${location.id}`),
    onSuccess: () => { setError(null); invalidate() },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo eliminar la ubicación.')),
  })

  return (
    <div className="px-5 py-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <p className="max-w-2xl text-[13px]" style={{ color: 'var(--text-muted)' }}>
          Un televisor de sala o una impresora de piso no los recibe nadie en mano: quedan
          <strong> en servicio</strong> en un sitio y responde por ellos el área. El responsable que
          indique aquí es quien firma el acta, cuando se emite.
        </p>
        <Button variant="primary" onClick={() => setCreating(true)}><Plus size={14} /> Nueva ubicación</Button>
      </div>

      {error && <div className="mt-4"><ErrorNote message={error} /></div>}

      {locations.isLoading ? <Loading /> : (locations.data?.length ?? 0) === 0 ? (
        <p className="mt-6 text-center text-[13px]" style={{ color: 'var(--text-muted)' }}>
          Todavía no hay ubicaciones. Cree la primera —«Sala de reuniones», «Recepción»— y podrá
          poner equipos en servicio en ella.
        </p>
      ) : (
        <div className="mt-4 overflow-x-auto">
          <table className="grid-table">
            <thead>
              <tr>
                <th>Ubicación</th><th>Tipo</th><th>Responsable</th>
                <th className="text-right">En servicio</th><th className="text-right">Equipos en el sitio</th>
                <th>Estado</th><th />
              </tr>
            </thead>
            <tbody>
              {paging.visible.map((location) => (
                <tr key={location.id} style={location.isActive ? undefined : { opacity: 0.55 }}>
                  <td>
                    <span className="font-semibold">{location.name}</span>
                    {location.description && (
                      <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>{location.description}</span>
                    )}
                  </td>
                  <td>{locationKindLabel[location.kind]}</td>
                  <td>
                    {location.responsibleName ? (
                      <Link to={`/personas/${location.responsibleEmployeeId}`} className="hover:underline">
                        {location.responsibleName}
                      </Link>
                    ) : (
                      <span style={{ color: 'var(--text-muted)' }}>Sin responsable</span>
                    )}
                  </td>
                  <td className="text-right tabular-nums">{location.assetsInService}</td>
                  <td className="text-right tabular-nums">
                    {location.assetsOnSite > 0 ? (
                      <Link to={`/equipos?ubicacion=${location.id}`} className="hover:underline">{location.assetsOnSite}</Link>
                    ) : location.assetsOnSite}
                  </td>
                  <td>
                    <Badge tone={location.isActive ? 'good' : 'neutral'}>
                      {location.isActive ? 'Activa' : 'Inactiva'}
                    </Badge>
                  </td>
                  <td className="space-x-2 text-right whitespace-nowrap">
                    <Button onClick={() => setEditing(location)}><Pencil size={13} /> Editar</Button>
                    <Button
                      variant="danger"
                      loading={remove.isPending}
                      onClick={() => remove.mutate(location)}
                    >
                      <Trash2 size={13} /> Eliminar
                    </Button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {(locations.data?.length ?? 0) > 0 && (
        <TablePager
          total={paging.total}
          page={paging.page}
          pageSize={paging.pageSize}
          onPageChange={paging.setPage}
          onPageSizeChange={paging.setPageSize}
          noun="ubicaciones"
          nounSingular="ubicación"
        />
      )}

      <p className="mt-4 text-[12px]" style={{ color: 'var(--text-muted)' }}>
        Una ubicación con equipos en servicio no se puede eliminar: retírelos primero. Los equipos
        que sólo la tienen como sitio físico quedan sin ubicación, sin tocar su custodia.
      </p>

      {(creating || editing) && (
        <LocationDialog
          location={editing ?? undefined}
          onClose={() => { setCreating(false); setEditing(null) }}
          onSaved={invalidate}
        />
      )}
    </div>
  )
}

function LocationDialog({ location, onClose, onSaved }: {
  location?: Location
  onClose: () => void
  onSaved: () => void
}) {
  const [form, setForm] = useState<LocationForm>(() => location
    ? {
        name: location.name,
        kind: location.kind,
        description: location.description ?? '',
        responsibleEmployeeId: location.responsibleEmployeeId ?? '',
        isActive: location.isActive,
      }
    : emptyForm)
  const [error, setError] = useState<string | null>(null)

  const isEdit = Boolean(location)
  const update = (patch: Partial<LocationForm>) => setForm({ ...form, ...patch })

  const employees = useQuery({
    queryKey: ['employees-all'],
    queryFn: async () =>
      (await api.get<Paged<Employee>>('/employees', { params: { pageSize: 200, status: 'Active' } })).data.items,
  })

  const save = useMutation({
    mutationFn: async () => {
      const body = {
        name: form.name,
        kind: form.kind,
        description: form.description || null,
        responsibleEmployeeId: form.responsibleEmployeeId || null,
        isActive: form.isActive,
      }
      return location ? api.put(`/locations/${location.id}`, body) : api.post('/locations', body)
    },
    onSuccess: () => { onSaved(); onClose() },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo guardar la ubicación.')),
  })

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-lg" style={{ background: 'var(--panel)' }}>
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">{isEdit ? 'Editar ubicación' : 'Nueva ubicación'}</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            El nombre es el que usa la gente en la oficina y no se puede repetir en la empresa.
          </p>
        </header>

        <form className="grid gap-4 px-5 py-5 sm:grid-cols-2" onSubmit={(e) => { e.preventDefault(); setError(null); save.mutate() }}>
          <div className="sm:col-span-2">
            <Field label="Nombre" required>
              <Input value={form.name} onChange={(e) => update({ name: e.target.value })} required placeholder="Sala de reuniones piso 3" autoFocus />
            </Field>
          </div>

          <Combobox
            label="Tipo de sitio"
            value={form.kind}
            onChange={(next) => update({ kind: next as LocationKind })}
            options={optionsFrom(locationKindLabel)}
          />

          <Combobox
            label="Responsable"
            value={form.responsibleEmployeeId}
            onChange={(next) => update({ responsibleEmployeeId: next })}
            placeholder="Sin responsable"
            searchPlaceholder="Nombre, cargo o área…"
            emptyMessage="Ninguna persona coincide"
            options={[
              { value: '', label: 'Sin responsable' },
              ...(employees.data ?? []).map((employee) => ({
                value: employee.id,
                label: employee.fullName,
                hint: [employee.position, employee.department].filter(Boolean).join(' · ') || undefined,
              })),
            ]}
          />

          <div className="sm:col-span-2">
            <Field label="Referencia" hint="Cómo encontrarla: piso, ala, edificio.">
              <Textarea rows={2} value={form.description} onChange={(e) => update({ description: e.target.value })} />
            </Field>
          </div>

          <div className="sm:col-span-2">
            <p className="rounded-sm border px-3 py-2 text-[12px]" style={{ borderColor: 'var(--line)', color: 'var(--text-muted)' }}>
              Sin responsable la ubicación sirve igual para poner equipos en servicio, pero no se
              podrá emitir acta: un acta necesita quién la firme.
            </p>
          </div>

          {isEdit && (
            <label className="flex cursor-pointer items-start gap-2.5 sm:col-span-2">
              <input
                type="checkbox" className="mt-0.5"
                checked={form.isActive}
                onChange={(e) => update({ isActive: e.target.checked })}
              />
              <span>
                <span className="block text-[13px] font-semibold">Activa</span>
                <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                  Una ubicación inactiva deja de ofrecerse, pero conserva lo que ya tiene en servicio.
                </span>
              </span>
            </label>
          )}

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex justify-end gap-2 sm:col-span-2">
            <Button type="button" onClick={onClose}>Cancelar</Button>
            <Button type="submit" variant="primary" loading={save.isPending}>
              {isEdit ? 'Guardar cambios' : 'Crear ubicación'}
            </Button>
          </div>
        </form>
      </div>
    </div>
  )
}

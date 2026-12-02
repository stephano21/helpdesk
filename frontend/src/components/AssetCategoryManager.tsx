import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Pencil, Plus, RotateCcw, Ban } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type { AssetCategory } from '../lib/types'
import { Badge, Button, ErrorNote, Field, Input, Loading } from './ui'
import { TablePager, useClientPaging } from './TablePager'

interface CategoryForm {
  name: string
  requiresSerial: boolean
  tracksSpecs: boolean
  sortOrder: string
  isActive: boolean
}

const emptyForm: CategoryForm = {
  name: '', requiresSerial: true, tracksSpecs: false, sortOrder: '', isActive: true,
}

/**
 * Catálogo de tipos de equipo. Es común a todas las empresas del grupo, así que lo que se
 * agregue aquí queda disponible en todas.
 */
export function AssetCategoryManager() {
  const queryClient = useQueryClient()
  const [editing, setEditing] = useState<AssetCategory | null>(null)
  const [creating, setCreating] = useState(false)

  const categories = useQuery({
    queryKey: ['asset-categories', 'all'],
    queryFn: async () =>
      (await api.get<AssetCategory[]>('/asset-categories', { params: { includeInactive: true } })).data,
  })

  // El catálogo llega entero de la API —son decenas de filas—, así que se pagina aquí.
  const paging = useClientPaging(categories.data)

  const invalidate = () => queryClient.invalidateQueries({ queryKey: ['asset-categories'] })

  const setActive = useMutation({
    mutationFn: async (category: AssetCategory) =>
      category.isActive
        ? api.delete(`/asset-categories/${category.id}`)
        : api.put(`/asset-categories/${category.id}`, {
            code: category.code,
            name: category.name,
            icon: category.icon,
            requiresSerial: category.requiresSerial,
            tracksSpecs: category.tracksSpecs,
            sortOrder: category.sortOrder,
            isActive: true,
          }),
    onSuccess: invalidate,
  })

  return (
    <div className="px-5 py-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <p className="max-w-2xl text-[13px]" style={{ color: 'var(--text-muted)' }}>
          Los tipos alimentan la columna TIPO del acta y el código forma la etiqueta del equipo
          (IC-<strong>LAP</strong>-0001). Este catálogo es común a todas las empresas del grupo: lo
          que agregue aquí queda disponible en todas.
        </p>
        <Button variant="primary" onClick={() => setCreating(true)}><Plus size={14} /> Nuevo tipo</Button>
      </div>

      {categories.isLoading ? <Loading /> : (
        <div className="mt-4 overflow-x-auto">
          <table className="grid-table">
            <thead>
              <tr>
                <th>Código</th><th>Tipo</th><th>Exige serie</th><th>Pide características</th>
                <th className="text-right">Equipos</th><th>Estado</th><th />
              </tr>
            </thead>
            <tbody>
              {paging.visible.map((category) => (
                <tr key={category.id} style={category.isActive ? undefined : { opacity: 0.55 }}>
                  <td><span className="tag">{category.code}</span></td>
                  <td className="font-semibold">{category.name}</td>
                  <td>{category.requiresSerial ? 'Sí' : 'No'}</td>
                  <td>{category.tracksSpecs ? 'Sí' : 'No'}</td>
                  <td className="text-right tabular-nums">{category.assetCount}</td>
                  <td>
                    <Badge tone={category.isActive ? 'good' : 'neutral'}>
                      {category.isActive ? 'Activo' : 'Inactivo'}
                    </Badge>
                  </td>
                  <td className="space-x-2 text-right whitespace-nowrap">
                    <Button onClick={() => setEditing(category)}><Pencil size={13} /> Editar</Button>
                    <Button
                      variant={category.isActive ? 'danger' : 'secondary'}
                      loading={setActive.isPending}
                      onClick={() => setActive.mutate(category)}
                    >
                      {category.isActive ? <><Ban size={13} /> Desactivar</> : <><RotateCcw size={13} /> Reactivar</>}
                    </Button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <TablePager
        total={paging.total}
        page={paging.page}
        pageSize={paging.pageSize}
        onPageChange={paging.setPage}
        onPageSizeChange={paging.setPageSize}
        noun="tipos de equipo"
        nounSingular="tipo de equipo"
      />

      <p className="mt-4 text-[12px]" style={{ color: 'var(--text-muted)' }}>
        Desactivar un tipo no toca los equipos que ya lo usan ni las actas emitidas: sólo deja de
        ofrecerse al registrar equipos nuevos.
      </p>

      {(creating || editing) && (
        <CategoryDialog
          category={editing ?? undefined}
          onClose={() => { setCreating(false); setEditing(null) }}
          onSaved={invalidate}
        />
      )}
    </div>
  )
}

function CategoryDialog({ category, onClose, onSaved }: {
  category?: AssetCategory
  onClose: () => void
  onSaved: () => void
}) {
  const [form, setForm] = useState<CategoryForm>(() => category
    ? {
        name: category.name,
        requiresSerial: category.requiresSerial,
        tracksSpecs: category.tracksSpecs,
        sortOrder: String(category.sortOrder),
        isActive: category.isActive,
      }
    : emptyForm)
  const [error, setError] = useState<string | null>(null)

  const isEdit = Boolean(category)
  const update = (patch: Partial<CategoryForm>) => setForm({ ...form, ...patch })

  const save = useMutation({
    mutationFn: async () => {
      const body = {
        name: form.name,
        icon: null,
        requiresSerial: form.requiresSerial,
        tracksSpecs: form.tracksSpecs,
        sortOrder: form.sortOrder ? Number(form.sortOrder) : 0,
        isActive: form.isActive,
      }
      return category
        ? api.put(`/asset-categories/${category.id}`, body)
        : api.post('/asset-categories', body)
    },
    onSuccess: () => { onSaved(); onClose() },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo guardar el tipo de equipo.')),
  })

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-lg">
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">{isEdit ? 'Editar tipo de equipo' : 'Nuevo tipo de equipo'}</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            Queda disponible en todas las empresas del grupo.
          </p>
        </header>

        <form className="grid gap-4 px-5 py-5 sm:grid-cols-2" onSubmit={(e) => { e.preventDefault(); setError(null); save.mutate() }}>
          <div className="sm:col-span-2">
            <Field
              label="Nombre"
              required
              hint={isEdit
                ? `El código ${category!.code} ya está impreso en las etiquetas de este tipo, así que no cambia al renombrarlo.`
                : 'El código corto de la etiqueta (IC-PRO-0001) sale del nombre; no hay que inventarlo.'}
            >
              <Input value={form.name} onChange={(e) => update({ name: e.target.value })} required placeholder="Proyector" autoFocus />
            </Field>
          </div>

          <div className="sm:col-span-2 space-y-2">
            <label className="flex cursor-pointer items-start gap-2.5">
              <input
                type="checkbox" className="mt-0.5"
                checked={form.requiresSerial}
                onChange={(e) => update({ requiresSerial: e.target.checked })}
              />
              <span>
                <span className="block text-[13px] font-semibold">Exigir número de serie</span>
                <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                  Actívelo para equipos con serie única. Déjelo apagado en accesorios como mouse o teclados.
                </span>
              </span>
            </label>

            <label className="flex cursor-pointer items-start gap-2.5">
              <input
                type="checkbox" className="mt-0.5"
                checked={form.tracksSpecs}
                onChange={(e) => update({ tracksSpecs: e.target.checked })}
              />
              <span>
                <span className="block text-[13px] font-semibold">Pedir características y almacenamiento</span>
                <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                  Para laptops, computadores o celulares, donde el acta detalla procesador, memoria y disco.
                </span>
              </span>
            </label>
          </div>

          <Field label="Orden en la lista" hint="Menor aparece primero. Vacío lo pone al final.">
            <Input type="number" min={0} value={form.sortOrder} onChange={(e) => update({ sortOrder: e.target.value })} />
          </Field>

          {isEdit && category!.assetCount > 0 && (
            <p className="self-end text-[12px]" style={{ color: 'var(--text-muted)' }}>
              {category!.assetCount} equipo(s) usan este tipo. Cambiar el nombre no altera las actas
              ya emitidas.
            </p>
          )}

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex justify-end gap-2 sm:col-span-2">
            <Button type="button" onClick={onClose}>Cancelar</Button>
            <Button type="submit" variant="primary" loading={save.isPending}>
              {isEdit ? 'Guardar cambios' : 'Crear tipo'}
            </Button>
          </div>
        </form>
      </div>
    </div>
  )
}

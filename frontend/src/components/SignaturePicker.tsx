import { useEffect, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Check, PenLine, Plus, Star, Trash2 } from 'lucide-react'
import { api, errorMessage } from '../lib/api'
import type { SavedSignature } from '../lib/types'
import { Badge, Button, ErrorNote, Field, Input, Loading } from './ui'
import { SignaturePad } from './SignaturePad'

/**
 * Las firmas son datos sensibles, así que su endpoint exige token. Una etiqueta <img> no manda
 * cabeceras, de modo que la imagen se descarga con el cliente autenticado y se muestra desde un
 * blob local, que se libera al desmontar para no dejar objetos colgando en memoria.
 */
function SignatureImage({ id, className }: { id: string; className?: string }) {
  const [src, setSrc] = useState<string | null>(null)

  useEffect(() => {
    let objectUrl: string | null = null
    let cancelled = false

    api.get(`/signatures/${id}/image`, { responseType: 'blob' })
      .then(({ data }) => {
        if (cancelled) return
        objectUrl = URL.createObjectURL(data as Blob)
        setSrc(objectUrl)
      })
      .catch(() => undefined)

    return () => {
      cancelled = true
      if (objectUrl) URL.revokeObjectURL(objectUrl)
    }
  }, [id])

  if (!src) return <span className={className} aria-hidden />
  // signature-ink invierte el trazo en modo oscuro; si no, quedaría negro sobre negro.
  return <img src={src} alt="" className={`signature-ink ${className ?? ''}`} />
}

export function useSavedSignatures() {
  return useQuery({
    queryKey: ['signatures'],
    queryFn: async () => (await api.get<SavedSignature[]>('/signatures')).data,
  })
}

/**
 * Elige una de las firmas guardadas del departamento de TI. Se usa al firmar un acta y al
 * emitirla, que es donde la misma rúbrica se repite entrega tras entrega.
 */
export function SignaturePicker({ value, onChange, emptyHint }: {
  value: string | null
  onChange: (id: string | null) => void
  emptyHint?: string
}) {
  const signatures = useSavedSignatures()

  if (signatures.isLoading) return <Loading label="Cargando firmas…" />

  if ((signatures.data?.length ?? 0) === 0) {
    return (
      <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
        {emptyHint ?? 'No hay firmas guardadas. Regístrelas en Configuración → Firmas de TI.'}
      </p>
    )
  }

  return (
    // Una columna: el selector vive en barras laterales estrechas, donde dos columnas
    // dejarían los nombres cortados a una letra.
    <ul className="space-y-1.5">
      {signatures.data!.map((signature) => {
        const selected = value === signature.id
        return (
          <li key={signature.id}>
            <button
              type="button"
              onClick={() => onChange(selected ? null : signature.id)}
              aria-pressed={selected}
              className="flex w-full items-center gap-3 rounded-sm border px-3 py-2 text-left transition-colors"
              style={{
                borderColor: selected ? 'var(--brand)' : 'var(--line)',
                background: selected ? 'color-mix(in oklab, var(--brand) 8%, transparent)' : 'var(--panel)',
              }}
            >
              <SignatureImage id={signature.id} className="h-8 w-16 shrink-0 object-contain" />
              <span className="min-w-0 flex-1">
                <span className="flex items-center gap-1.5">
                  <span className="truncate text-[13px] font-semibold">{signature.name}</span>
                  {signature.isDefault && (
                    <Star size={11} className="shrink-0" style={{ color: 'var(--brand)' }} aria-label="Predeterminada" />
                  )}
                </span>
                {signature.position && (
                  <span className="block truncate text-[11px]" style={{ color: 'var(--text-muted)' }}>
                    {signature.position}
                  </span>
                )}
              </span>
              {selected && <Check size={16} className="shrink-0" style={{ color: 'var(--brand)' }} aria-hidden />}
            </button>
          </li>
        )
      })}
    </ul>
  )
}

/** Administración de la libreta de firmas: registrar, marcar la predeterminada y dar de baja. */
export function SignatureManager() {
  const queryClient = useQueryClient()
  const signatures = useSavedSignatures()
  const [creating, setCreating] = useState(false)
  const [form, setForm] = useState({ name: '', position: '' })
  const [image, setImage] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const invalidate = () => queryClient.invalidateQueries({ queryKey: ['signatures'] })

  const create = useMutation({
    mutationFn: async () =>
      api.post('/signatures', { name: form.name, position: form.position || null, imagePngBase64: image }),
    onSuccess: () => {
      setCreating(false)
      setForm({ name: '', position: '' })
      setImage(null)
      invalidate()
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo guardar la firma.')),
  })

  const setDefault = useMutation({
    mutationFn: async (id: string) => api.post(`/signatures/${id}/default`),
    onSuccess: invalidate,
  })

  const remove = useMutation({
    mutationFn: async (id: string) => api.delete(`/signatures/${id}`),
    onSuccess: invalidate,
  })

  return (
    <div className="px-5 py-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <p className="max-w-xl text-[13px]" style={{ color: 'var(--text-muted)' }}>
          Quien entrega los equipos firma todas las actas. Registre aquí su rúbrica una vez y luego
          elíjala al emitir o firmar, en vez de volver a dibujarla cada vez.
        </p>
        <Button variant="primary" onClick={() => setCreating((open) => !open)}>
          <Plus size={14} /> Registrar firma
        </Button>
      </div>

      {creating && (
        <form
          className="mt-4 grid gap-4 rounded-sm border p-4 sm:grid-cols-2"
          style={{ borderColor: 'var(--line)' }}
          onSubmit={(e) => { e.preventDefault(); setError(null); create.mutate() }}
        >
          <Field label="Nombre de quien firma" required>
            <Input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} required placeholder="Sebastián Chang" />
          </Field>
          <Field label="Cargo">
            <Input value={form.position} onChange={(e) => setForm({ ...form, position: e.target.value })} placeholder="Jefe de Sistemas" />
          </Field>

          <div className="sm:col-span-2">
            <SignaturePad label="Rúbrica" onChange={setImage} />
          </div>

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex justify-end gap-2 sm:col-span-2">
            <Button type="button" onClick={() => setCreating(false)}>Cancelar</Button>
            <Button type="submit" variant="primary" loading={create.isPending} disabled={!image || !form.name.trim()}>
              Guardar firma
            </Button>
          </div>
        </form>
      )}

      {signatures.isLoading ? (
        <Loading />
      ) : (signatures.data?.length ?? 0) === 0 ? (
        <p className="mt-6 text-center text-[13px]" style={{ color: 'var(--text-muted)' }}>
          Todavía no hay firmas guardadas.
        </p>
      ) : (
        <ul className="mt-4 divide-y" style={{ borderColor: 'var(--line)' }}>
          {signatures.data!.map((signature) => (
            <li key={signature.id} className="flex flex-wrap items-center gap-3 py-3">
              <SignatureImage id={signature.id} className="h-10 w-28 shrink-0 object-contain" />
              <span className="min-w-0 flex-1">
                <span className="flex items-center gap-2">
                  <span className="text-[14px] font-bold">{signature.name}</span>
                  {signature.isDefault && <Badge tone="brand"><Star size={10} /> Predeterminada</Badge>}
                </span>
                <span className="block text-[12px]" style={{ color: 'var(--text-muted)' }}>
                  {signature.position ?? 'Sin cargo'} · usada {signature.timesUsed} vez(ces)
                </span>
              </span>
              {!signature.isDefault && (
                <Button onClick={() => setDefault.mutate(signature.id)}>
                  <Star size={13} /> Usar por defecto
                </Button>
              )}
              <Button variant="danger" onClick={() => remove.mutate(signature.id)}>
                <Trash2 size={13} /> Dar de baja
              </Button>
            </li>
          ))}
        </ul>
      )}

      <p className="mt-4 flex items-start gap-2 text-[12px]" style={{ color: 'var(--text-muted)' }}>
        <PenLine size={13} className="mt-0.5 shrink-0" aria-hidden />
        Dar de baja una firma no altera las actas ya emitidas: cada acta guarda su propia copia de
        la rúbrica en el momento de firmarse.
      </p>
    </div>
  )
}

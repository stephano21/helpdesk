import { useMemo, useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api, errorMessage } from '../lib/api'
import type { Asset, AssetCategory, AssetCondition, Location } from '../lib/types'
import { assetConditionLabel } from '../lib/format'
import { Button, ErrorNote, Field, Input, Tag, Textarea } from './ui'
import { Combobox, optionsFrom } from './Combobox'

interface AssetForm {
  name: string
  categoryId: string
  brand: string
  model: string
  characteristics: string
  storage: string
  condition: AssetCondition
  locationId: string
  purchaseDate: string
  purchaseCost: string
  supplierName: string
  invoiceNumber: string
  warrantyUntil: string
  notes: string
}

const emptyForm = (categoryId: string): AssetForm => ({
  name: '', categoryId, brand: '', model: '', characteristics: '', storage: '',
  condition: 'Good', locationId: '', purchaseDate: '', purchaseCost: '',
  supplierName: '', invoiceNumber: '', warrantyUntil: '', notes: '',
})

/**
 * Lo que se copia al duplicar. Queda fuera lo que identifica a un aparato concreto —la etiqueta la
 * pone el sistema, y serie, MAC e IMEI son de cada unidad— y también el estado: un equipo recién
 * registrado no lo tiene nadie, aunque se haya copiado de uno que sí estaba asignado.
 */
const fromAsset = (asset: Asset): AssetForm => ({
  name: asset.name,
  categoryId: asset.categoryId,
  brand: asset.brand ?? '',
  model: asset.model ?? '',
  characteristics: asset.characteristics ?? '',
  storage: asset.storage ?? '',
  condition: asset.condition,
  locationId: asset.locationId ?? '',
  purchaseDate: asset.purchaseDate ?? '',
  purchaseCost: asset.purchaseCost != null ? String(asset.purchaseCost) : '',
  supplierName: asset.supplierName ?? '',
  invoiceNumber: asset.invoiceNumber ?? '',
  warrantyUntil: asset.warrantyUntil ?? '',
  notes: asset.notes ?? '',
})

/**
 * Alta de equipos, en sus dos usos: registrar uno desde cero, o duplicar uno que ya existe.
 *
 * Duplicar es lo que resuelve el caso real —diez televisores de la misma factura—: los datos de
 * compra, que son los que más se teclean, viajan copiados y lo único que queda por escribir son
 * las series. Se pegan una por línea y se crean los diez de una vez.
 */
export function AssetDialog({ categories, locations, duplicateOf, onClose }: {
  categories: AssetCategory[]
  locations: Location[]
  /** Equipo del que se copian los datos. Sin él, el formulario va en blanco. */
  duplicateOf?: Asset
  onClose: () => void
}) {
  const queryClient = useQueryClient()
  const isDuplicate = Boolean(duplicateOf)

  const [form, setForm] = useState<AssetForm>(
    () => duplicateOf ? fromAsset(duplicateOf) : emptyForm(categories[0]?.id ?? ''),
  )
  const [serialsText, setSerialsText] = useState('')
  const [quantity, setQuantity] = useState('1')
  const [error, setError] = useState<string | null>(null)

  const category = categories.find((c) => c.id === form.categoryId)
  const update = (patch: Partial<AssetForm>) => setForm({ ...form, ...patch })

  const serials = useMemo(
    () => serialsText.split('\n').map((line) => line.trim()).filter(Boolean),
    [serialsText],
  )

  // Las series mandan sobre la cantidad: si se pegaron diez, se crean diez. La cantidad sólo
  // cuenta para lo que no lleva serie, como un teclado o un mouse.
  const count = serials.length > 0 ? serials.length : Math.max(1, Number(quantity) || 1)
  const repeated = useMemo(() => {
    const vistas = new Set<string>()
    const dobles = new Set<string>()
    for (const s of serials) {
      const clave = s.toLowerCase()
      if (vistas.has(clave)) dobles.add(s)
      vistas.add(clave)
    }
    return [...dobles]
  }, [serials])

  const missingSerials = Boolean(category?.requiresSerial) && serials.length === 0
  const canSubmit = Boolean(form.name.trim()) && Boolean(form.categoryId)
    && !missingSerials && repeated.length === 0

  const create = useMutation({
    mutationFn: async () => {
      const { data } = await api.post<{ created: number; assets: { assetTag: string }[] }>('/assets/bulk', {
        name: form.name,
        categoryId: form.categoryId,
        brand: form.brand || null,
        model: form.model || null,
        characteristics: form.characteristics || null,
        storage: form.storage || null,
        condition: form.condition,
        locationId: form.locationId || null,
        purchaseDate: form.purchaseDate || null,
        purchaseCost: form.purchaseCost ? Number(form.purchaseCost) : null,
        currency: 'USD',
        supplierName: form.supplierName || null,
        invoiceNumber: form.invoiceNumber || null,
        warrantyUntil: form.warrantyUntil || null,
        notes: form.notes || null,
        units: serials.length > 0 ? serials.map((serialNumber) => ({ serialNumber })) : null,
        quantity: serials.length > 0 ? serials.length : count,
      })
      return data
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['assets'] })
      queryClient.invalidateQueries({ queryKey: ['assets-summary'] })
      queryClient.invalidateQueries({ queryKey: ['locations'] })
      onClose()
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudieron registrar los equipos.')),
  })

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-2xl" style={{ background: 'var(--panel)' }}>
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">
            {isDuplicate ? 'Duplicar equipo' : 'Registrar equipo'}
          </h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            {isDuplicate ? (
              <>
                Se copian los datos de <Tag>{duplicateOf!.assetTag}</Tag>, incluida la compra
                —proveedor, factura, costo y garantía—. Quedan fuera la etiqueta, que la asigna el
                sistema, y la serie, que es de cada aparato.
              </>
            ) : (
              <>
                La etiqueta interna se asigna sola al guardar, según la empresa y el tipo. Los datos
                de serie, características y almacenamiento son los que se imprimen en el acta.
              </>
            )}
          </p>
        </header>

        <form
          className="grid gap-4 px-5 py-5 sm:grid-cols-2"
          onSubmit={(e) => { e.preventDefault(); setError(null); create.mutate() }}
        >
          <Combobox
            label="Tipo de equipo"
            required
            value={form.categoryId}
            onChange={(next) => update({ categoryId: next })}
            options={categories.map((c) => ({ value: c.id, label: c.name }))}
            searchPlaceholder="Laptop, monitor, teclado…"
          />

          <Field label="Nombre" required>
            <Input value={form.name} onChange={(e) => update({ name: e.target.value })} required placeholder="Televisor Samsung 55&quot;" />
          </Field>

          {/* Bloque de cuántos y cuáles: es el corazón de la duplicación. */}
          <div
            className="rounded-sm border p-3 sm:col-span-2"
            style={{ borderColor: 'var(--line)', background: 'color-mix(in oklab, var(--brand) 3%, transparent)' }}
          >
            <Field
              label={category?.requiresSerial ? 'Números de serie' : 'Números de serie (opcional)'}
              required={category?.requiresSerial}
              hint="Uno por línea. Se registra un equipo por cada serie, así que pegar diez crea diez."
              error={repeated.length > 0 ? `Series repetidas: ${repeated.join(', ')}` : undefined}
            >
              <Textarea
                rows={Math.min(8, Math.max(3, serials.length + 1))}
                value={serialsText}
                onChange={(e) => setSerialsText(e.target.value)}
                placeholder={'MY3X9D69XW\nG3WXVXY9P5\nJKD2QF2QD0'}
                style={{ fontFamily: 'ui-monospace, monospace' }}
              />
            </Field>

            {!category?.requiresSerial && serials.length === 0 && (
              <div className="mt-3 max-w-[200px]">
                <Field label="Cantidad" hint="Para lo que no lleva serie, como un teclado.">
                  <Input
                    type="number" min={1} max={100}
                    value={quantity}
                    onChange={(e) => setQuantity(e.target.value)}
                  />
                </Field>
              </div>
            )}

            <p className="mt-3 text-[13px] font-semibold">
              {missingSerials
                ? <span style={{ color: 'var(--color-alert)' }}>Indique al menos una serie: «{category?.name}» la exige.</span>
                : <>Se registrarán <span style={{ color: 'var(--brand)' }}>{count}</span> equipo(s).</>}
            </p>
          </div>

          <Field label="Marca"><Input value={form.brand} onChange={(e) => update({ brand: e.target.value })} /></Field>
          <Field label="Modelo"><Input value={form.model} onChange={(e) => update({ model: e.target.value })} /></Field>

          <Field label="Características" hint="Columna CARACTERÍSTICAS del acta.">
            <Input value={form.characteristics} onChange={(e) => update({ characteristics: e.target.value })} placeholder="Core i7 12va, 16 GB RAM" />
          </Field>

          <Field label="Almacenamiento" hint="Columna ALMACENAMIENTO del acta.">
            <Input value={form.storage} onChange={(e) => update({ storage: e.target.value })} placeholder="SSD 512 GB" />
          </Field>

          <Combobox
            label="Condición"
            value={form.condition}
            onChange={(next) => update({ condition: next as AssetCondition })}
            options={optionsFrom(assetConditionLabel)}
          />

          <Combobox
            label="Ubicación"
            value={form.locationId}
            onChange={(next) => update({ locationId: next })}
            placeholder="Sin ubicación"
            searchPlaceholder="Sala, bodega, recepción…"
            emptyMessage="Créela en Configuración → Ubicaciones"
            options={[
              { value: '', label: 'Sin ubicación' },
              ...locations.map((location) => ({ value: location.id, label: location.name })),
            ]}
          />

          <Field label="Fecha de compra"><Input type="date" value={form.purchaseDate} onChange={(e) => update({ purchaseDate: e.target.value })} /></Field>
          <Field label="Costo por equipo (USD)" hint="De cada uno, no del total de la compra.">
            <Input type="number" step="0.01" min="0" value={form.purchaseCost} onChange={(e) => update({ purchaseCost: e.target.value })} />
          </Field>
          <Field label="Proveedor"><Input value={form.supplierName} onChange={(e) => update({ supplierName: e.target.value })} /></Field>
          <Field label="Factura"><Input value={form.invoiceNumber} onChange={(e) => update({ invoiceNumber: e.target.value })} /></Field>
          <Field label="Garantía hasta"><Input type="date" value={form.warrantyUntil} onChange={(e) => update({ warrantyUntil: e.target.value })} /></Field>

          <div className="sm:col-span-2">
            <Field label="Notas"><Textarea rows={2} value={form.notes} onChange={(e) => update({ notes: e.target.value })} /></Field>
          </div>

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex justify-end gap-2 sm:col-span-2">
            <Button type="button" onClick={onClose}>Cancelar</Button>
            <Button type="submit" variant="primary" disabled={!canSubmit} loading={create.isPending}>
              {count === 1 ? 'Registrar equipo' : `Registrar ${count} equipos`}
            </Button>
          </div>
        </form>
      </div>
    </div>
  )
}

import { useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api, errorMessage } from '../lib/api'
import type { Asset, AssetCategory, AssetCondition, AssetStatus, Location } from '../lib/types'
import { assetConditionLabel, assetStatusLabel } from '../lib/format'
import { Button, ErrorNote, Field, Input, Tag, Textarea } from './ui'
import { Combobox, optionsFrom } from './Combobox'

/**
 * Estados que se ponen a mano. Asignado y En servicio quedan fuera: los pone la custodia (acta o
 * puesta en servicio), porque detrás de ellos tiene que haber una tenencia que los respalde.
 */
const manualStatuses: AssetStatus[] = ['Available', 'InRepair', 'Reserved', 'Retired', 'Lost', 'Stolen']

/**
 * Edición de la ficha de un equipo, estado incluido. La etiqueta no se toca: la asigna el sistema
 * y las actas emitidas la citan.
 */
export function EditAssetDialog({ asset, categories, locations, onClose }: {
  asset: Asset
  categories: AssetCategory[]
  locations: Location[]
  onClose: () => void
}) {
  const queryClient = useQueryClient()

  const [form, setForm] = useState({
    name: asset.name,
    categoryId: asset.categoryId,
    brand: asset.brand ?? '',
    model: asset.model ?? '',
    serialNumber: asset.serialNumber ?? '',
    macAddress: asset.macAddress ?? '',
    imeiOrPhoneNumber: asset.imeiOrPhoneNumber ?? '',
    characteristics: asset.characteristics ?? '',
    storage: asset.storage ?? '',
    condition: asset.condition,
    status: asset.status,
    statusReason: '',
    locationId: asset.locationId ?? '',
    purchaseDate: asset.purchaseDate ?? '',
    purchaseCost: asset.purchaseCost != null ? String(asset.purchaseCost) : '',
    supplierName: asset.supplierName ?? '',
    invoiceNumber: asset.invoiceNumber ?? '',
    warrantyUntil: asset.warrantyUntil ?? '',
    notes: asset.notes ?? '',
  })
  const [error, setError] = useState<string | null>(null)
  const update = (patch: Partial<typeof form>) => setForm({ ...form, ...patch })

  // Un tipo desactivado ya no se ofrece para equipos nuevos, pero el que lo usa tiene que poder
  // seguir mostrándolo.
  const categoryOptions = categories.map((c) => ({ value: c.id, label: c.name }))
  if (!categories.some((c) => c.id === asset.categoryId)) {
    categoryOptions.unshift({ value: asset.categoryId, label: `${asset.categoryName} (inactivo)` })
  }
  const category = categories.find((c) => c.id === form.categoryId)

  const custodyLocked = asset.status === 'Assigned' || asset.status === 'InService'
  const statusChanged = form.status !== asset.status
  const missingSerial = Boolean(category?.requiresSerial) && !form.serialNumber.trim()
  const canSubmit = Boolean(form.name.trim()) && Boolean(form.categoryId) && !missingSerial

  const save = useMutation({
    mutationFn: async () =>
      api.put(`/assets/${asset.id}`, {
        name: form.name,
        categoryId: form.categoryId,
        brand: form.brand || null,
        model: form.model || null,
        serialNumber: form.serialNumber || null,
        macAddress: form.macAddress || null,
        imeiOrPhoneNumber: form.imeiOrPhoneNumber || null,
        characteristics: form.characteristics || null,
        storage: form.storage || null,
        condition: form.condition,
        status: form.status,
        statusReason: statusChanged ? form.statusReason || null : null,
        locationId: form.locationId || null,
        purchaseDate: form.purchaseDate || null,
        purchaseCost: form.purchaseCost ? Number(form.purchaseCost) : null,
        currency: asset.currency,
        supplierName: form.supplierName || null,
        invoiceNumber: form.invoiceNumber || null,
        warrantyUntil: form.warrantyUntil || null,
        notes: form.notes || null,
      }),
    onSuccess: () => {
      for (const key of ['asset', 'asset-history', 'assets', 'assets-summary', 'locations']) {
        queryClient.invalidateQueries({ queryKey: [key] })
      }
      onClose()
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudieron guardar los cambios.')),
  })

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-2xl" style={{ background: 'var(--panel)' }}>
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">Editar equipo</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            La etiqueta <Tag>{asset.assetTag}</Tag> no cambia: la asigna el sistema y las actas
            emitidas la citan. Cada cambio queda en la bitácora.
          </p>
        </header>

        <form
          className="grid gap-4 px-5 py-5 sm:grid-cols-2"
          onSubmit={(e) => { e.preventDefault(); setError(null); save.mutate() }}
        >
          {/* El estado va primero: es lo que más se viene a cambiar. */}
          <div
            className="rounded-sm border p-3 sm:col-span-2"
            style={{ borderColor: 'var(--line)', background: 'color-mix(in oklab, var(--brand) 3%, transparent)' }}
          >
            <div className="grid gap-4 sm:grid-cols-2">
              <Combobox
                label="Estado"
                value={form.status}
                onChange={(next) => update({ status: next as AssetStatus })}
                disabled={custodyLocked}
                hint={custodyLocked
                  ? asset.status === 'Assigned'
                    ? 'Está asignado: se libera con un acta de devolución.'
                    : 'Está en servicio: se libera con «Retirar de servicio».'
                  : 'Para asignarlo emita un acta; para dejarlo en una sala, «Poner en servicio».'}
                options={(custodyLocked ? [asset.status] : manualStatuses)
                  .map((value) => ({ value, label: assetStatusLabel[value] }))}
              />

              <Combobox
                label="Condición"
                value={form.condition}
                onChange={(next) => update({ condition: next as AssetCondition })}
                options={optionsFrom(assetConditionLabel)}
              />
            </div>

            {statusChanged && (
              <div className="mt-3">
                <Field
                  label="Motivo del cambio"
                  hint={`${assetStatusLabel[asset.status]} → ${assetStatusLabel[form.status]}. Queda escrito en la bitácora.`}
                >
                  <Input
                    value={form.statusReason}
                    onChange={(e) => update({ statusReason: e.target.value })}
                    placeholder="Pantalla rota, enviado al servicio técnico…"
                  />
                </Field>
              </div>
            )}
          </div>

          <Combobox
            label="Tipo de equipo"
            required
            value={form.categoryId}
            onChange={(next) => update({ categoryId: next })}
            options={categoryOptions}
            searchPlaceholder="Laptop, monitor, teclado…"
          />

          <Field label="Nombre" required>
            <Input value={form.name} onChange={(e) => update({ name: e.target.value })} required />
          </Field>

          <Field
            label={category?.requiresSerial ? 'Número de serie' : 'Número de serie (opcional)'}
            required={category?.requiresSerial}
            error={missingSerial ? `«${category?.name}» exige número de serie.` : undefined}
          >
            <Input
              value={form.serialNumber}
              onChange={(e) => update({ serialNumber: e.target.value })}
              style={{ fontFamily: 'ui-monospace, monospace' }}
            />
          </Field>

          <Field label="Marca"><Input value={form.brand} onChange={(e) => update({ brand: e.target.value })} /></Field>
          <Field label="Modelo"><Input value={form.model} onChange={(e) => update({ model: e.target.value })} /></Field>

          <Field label="Dirección MAC">
            <Input value={form.macAddress} onChange={(e) => update({ macAddress: e.target.value })} style={{ fontFamily: 'ui-monospace, monospace' }} />
          </Field>
          <Field label="IMEI o número de teléfono">
            <Input value={form.imeiOrPhoneNumber} onChange={(e) => update({ imeiOrPhoneNumber: e.target.value })} />
          </Field>

          <Field label="Características" hint="Columna CARACTERÍSTICAS del acta.">
            <Input value={form.characteristics} onChange={(e) => update({ characteristics: e.target.value })} />
          </Field>

          <Field label="Almacenamiento" hint="Columna ALMACENAMIENTO del acta.">
            <Input value={form.storage} onChange={(e) => update({ storage: e.target.value })} />
          </Field>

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
          <Field label={`Costo (${asset.currency})`}>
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
            <Button type="submit" variant="primary" disabled={!canSubmit} loading={save.isPending}>
              Guardar cambios
            </Button>
          </div>
        </form>
      </div>
    </div>
  )
}

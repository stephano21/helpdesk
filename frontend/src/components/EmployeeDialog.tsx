import { useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { api, errorMessage } from '../lib/api'
import type { Employee, EmployeeStatus } from '../lib/types'
import { employeeStatusLabel } from '../lib/format'
import { Button, ErrorNote, Field, Input } from './ui'
import { Combobox, optionsFrom } from './Combobox'

interface EmployeeForm {
  fullName: string
  code: string
  documentId: string
  position: string
  department: string
  email: string
  phone: string
  location: string
  status: EmployeeStatus
  hireDate: string
  terminationDate: string
}

function toForm(employee?: Employee): EmployeeForm {
  return {
    fullName: employee?.fullName ?? '',
    code: employee?.code ?? '',
    documentId: employee?.documentId ?? '',
    position: employee?.position ?? '',
    department: employee?.department ?? '',
    email: employee?.email ?? '',
    phone: employee?.phone ?? '',
    location: employee?.location ?? '',
    status: employee?.status ?? 'Active',
    hireDate: employee?.hireDate ?? '',
    terminationDate: employee?.terminationDate ?? '',
  }
}

/**
 * Ficha de una persona. El mismo formulario da de alta y edita, para que los dos caminos
 * no se desincronicen cuando se agregue un campo.
 */
export function EmployeeDialog({ employee, onClose, onSaved }: {
  employee?: Employee
  onClose: () => void
  onSaved?: (id: string) => void
}) {
  const queryClient = useQueryClient()
  const [form, setForm] = useState<EmployeeForm>(() => toForm(employee))
  const [error, setError] = useState<string | null>(null)

  const isEdit = Boolean(employee)
  const update = (patch: Partial<EmployeeForm>) => setForm({ ...form, ...patch })

  const save = useMutation({
    mutationFn: async () => {
      const body = {
        ...form,
        hireDate: form.hireDate || null,
        terminationDate: form.terminationDate || null,
      }

      if (employee) {
        await api.put(`/employees/${employee.id}`, body)
        return employee.id
      }

      const { data } = await api.post<{ id: string }>('/employees', body)
      return data.id
    },
    onSuccess: (id) => {
      // Se invalidan listado y ficha: los dos muestran los mismos datos.
      queryClient.invalidateQueries({ queryKey: ['employees'] })
      queryClient.invalidateQueries({ queryKey: ['employees-all'] })
      queryClient.invalidateQueries({ queryKey: ['employee', id] })
      onSaved?.(id)
      onClose()
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudieron guardar los datos.')),
  })

  // Marcar la salida de alguien que todavía tiene equipos deja huérfana la custodia.
  const leavingWithAssets =
    Boolean(form.terminationDate) && (employee?.assignedAssetsCount ?? 0) > 0

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-xl">
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">{isEdit ? 'Editar persona' : 'Agregar persona'}</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            El nombre y el cargo se imprimen en el acta de entrega.
            {isEdit && ' Los cambios no alteran las actas ya emitidas, que guardan los datos del momento en que se firmaron.'}
          </p>
        </header>

        <form
          className="grid gap-4 px-5 py-5 sm:grid-cols-2"
          onSubmit={(e) => { e.preventDefault(); setError(null); save.mutate() }}
        >
          <div className="sm:col-span-2">
            <Field label="Nombre completo" required>
              <Input value={form.fullName} onChange={(e) => update({ fullName: e.target.value })} required autoFocus />
            </Field>
          </div>

          <Field label="Cédula">
            <Input value={form.documentId} onChange={(e) => update({ documentId: e.target.value })} />
          </Field>
          <Field label="Código de nómina">
            <Input value={form.code} onChange={(e) => update({ code: e.target.value })} />
          </Field>

          <Field label="Cargo">
            <Input value={form.position} onChange={(e) => update({ position: e.target.value })} />
          </Field>
          <Field label="Área">
            <Input value={form.department} onChange={(e) => update({ department: e.target.value })} />
          </Field>

          <Field label="Correo">
            <Input type="email" value={form.email} onChange={(e) => update({ email: e.target.value })} />
          </Field>
          <Field label="Teléfono">
            <Input value={form.phone} onChange={(e) => update({ phone: e.target.value })} />
          </Field>

          <Field label="Ubicación">
            <Input value={form.location} onChange={(e) => update({ location: e.target.value })} />
          </Field>
          <Combobox
            label="Estado"
            value={form.status}
            onChange={(next) => update({ status: next as EmployeeStatus })}
            options={optionsFrom(employeeStatusLabel)}
          />

          <Field label="Fecha de ingreso">
            <Input type="date" value={form.hireDate} onChange={(e) => update({ hireDate: e.target.value })} />
          </Field>
          <Field label="Fecha de salida" hint="Se llena cuando la persona deja la empresa.">
            <Input
              type="date"
              value={form.terminationDate}
              min={form.hireDate || undefined}
              onChange={(e) => update({ terminationDate: e.target.value })}
            />
          </Field>

          {leavingWithAssets && (
            <div className="sm:col-span-2">
              <p
                className="rounded-sm border px-3 py-2 text-[13px]"
                style={{
                  borderColor: 'color-mix(in oklab, var(--color-signal) 35%, transparent)',
                  background: 'color-mix(in oklab, var(--color-signal) 8%, transparent)',
                  color: 'var(--color-signal)',
                }}
              >
                Esta persona todavía tiene {employee!.assignedAssetsCount} equipo(s) en su poder.
                Registre el acta de devolución antes de darle salida, o el inventario quedará
                asignado a alguien que ya no está.
              </p>
            </div>
          )}

          {isEdit && employee?.userEmail && (
            <p className="text-[12px] sm:col-span-2" style={{ color: 'var(--text-muted)' }}>
              Entra al portal con <strong>{employee.userEmail}</strong>. Cambiar el correo de aquí no
              cambia el de su cuenta: eso se hace en Configuración → Usuarios.
            </p>
          )}

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex justify-end gap-2 sm:col-span-2">
            <Button type="button" onClick={onClose}>Cancelar</Button>
            <Button type="submit" variant="primary" loading={save.isPending}>
              {isEdit ? 'Guardar cambios' : 'Agregar persona'}
            </Button>
          </div>
        </form>
      </div>
    </div>
  )
}

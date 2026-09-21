import { useRef, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeft, Ban, Download, Eraser, FileSignature, Pencil, RefreshCw, Upload, UserCog } from 'lucide-react'
import { api, errorMessage, readSession } from '../lib/api'
import type { Acta } from '../lib/types'
import { actaStatusLabel, actaTypeLabel, formatDate, formatDateTime } from '../lib/format'
import { Badge, Button, ErrorNote, Eyebrow, Field, Input, Loading, PageHeader, Panel, Tag, Textarea } from '../components/ui'
import { SignaturePad } from '../components/SignaturePad'
import { SignaturePicker, useSavedSignatures } from '../components/SignaturePicker'
import { useAuth } from '../lib/auth'

export default function ActaDetailPage() {
  const { id = '' } = useParams()
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const { isCompanyAdmin } = useAuth()
  const fileInput = useRef<HTMLInputElement>(null)
  const [error, setError] = useState<string | null>(null)
  const [voiding, setVoiding] = useState(false)
  const [voidReason, setVoidReason] = useState('')
  // Anular para corregir: tras anular se abre la nueva acta ya precargada con lo mismo.
  const [reissue, setReissue] = useState(false)
  const [editing, setEditing] = useState(false)

  const acta = useQuery({
    queryKey: ['acta', id],
    queryFn: async () => (await api.get<Acta>(`/actas/${id}`)).data,
  })

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ['acta', id] })
    queryClient.invalidateQueries({ queryKey: ['actas'] })
  }

  const sign = useMutation({
    mutationFn: async (input: { isEmitter: boolean; dataUrl?: string; savedSignatureId?: string }) =>
      api.post(`/actas/${id}/sign`, {
        isEmitter: input.isEmitter,
        signaturePngBase64: input.dataUrl ?? null,
        savedSignatureId: input.savedSignatureId ?? null,
      }),
    onSuccess: invalidate,
    onError: (cause) => setError(errorMessage(cause, 'No se pudo guardar la firma.')),
  })

  const uploadScan = useMutation({
    mutationFn: async (file: File) => {
      const body = new FormData()
      body.append('file', file)
      return api.post(`/actas/${id}/scan`, body, { headers: { 'Content-Type': 'multipart/form-data' } })
    },
    onSuccess: invalidate,
    onError: (cause) => setError(errorMessage(cause, 'No se pudo subir el archivo.')),
  })

  // Firmar en el lado equivocado pasa; poder quitar sólo esa firma evita rehacer la otra.
  const removeSignature = useMutation({
    mutationFn: async (isEmitter: boolean) =>
      api.delete(`/actas/${id}/sign`, { params: { isEmitter } }),
    onSuccess: invalidate,
    onError: (cause) => setError(errorMessage(cause, 'No se pudo quitar la firma.')),
  })

  const sync = useMutation({
    mutationFn: async () => api.post(`/actas/${id}/sync`),
    onSuccess: invalidate,
    onError: (cause) => setError(errorMessage(cause, 'No se pudieron traer los datos actuales.')),
  })

  const regenerate = useMutation({
    mutationFn: async () => api.post(`/actas/${id}/regenerate`),
    onSuccess: invalidate,
    onError: (cause) => setError(errorMessage(cause, 'No se pudo regenerar el PDF.')),
  })

  const voidActa = useMutation({
    mutationFn: async () => api.post(`/actas/${id}/void`, { reason: voidReason }),
    onSuccess: () => {
      setVoiding(false)
      setVoidReason('')
      invalidate()
      if (reissue) navigate(`/actas/nueva?reemplaza=${id}`)
    },
    onError: (cause) => setError(errorMessage(cause, 'No se pudo anular el acta.')),
  })

  if (acta.isLoading || !acta.data) return <Loading />
  const doc = acta.data

  // La descarga necesita el token, así que se resuelve como blob en vez de un enlace directo.
  async function download(kind: 'pdf' | 'scan') {
    try {
      const response = await api.get(`/actas/${id}/${kind}`, { responseType: 'blob' })
      const url = URL.createObjectURL(response.data as Blob)
      const link = document.createElement('a')
      link.href = url
      link.download = `${doc.number}${kind === 'scan' ? '-firmada' : ''}.pdf`
      link.click()
      URL.revokeObjectURL(url)
    } catch (cause) {
      setError(errorMessage(cause, 'No se pudo descargar el archivo.'))
    }
  }

  const canSign = doc.status !== 'Voided'
  const session = readSession()

  return (
    <>
      <Link to="/actas" className="mb-4 inline-flex items-center gap-1.5 text-[13px]" style={{ color: 'var(--text-muted)' }}>
        <ArrowLeft size={14} /> Actas
      </Link>

      <PageHeader
        eyebrow={`${actaTypeLabel[doc.type]} · ${formatDate(doc.actaDate)}`}
        title={doc.title}
        actions={
          <>
            <Tag>{doc.number}</Tag>
            <Badge tone={doc.status === 'Signed' ? 'good' : doc.status === 'Voided' ? 'critical' : 'neutral'}>
              {actaStatusLabel[doc.status]}
            </Badge>
            {doc.isLegacy && <Badge>Histórica</Badge>}
            {doc.hasPdf && <Button onClick={() => download('pdf')}><Download size={14} /> PDF</Button>}
            {doc.hasSignedScan && <Button onClick={() => download('scan')}><Download size={14} /> Escaneo firmado</Button>}
          </>
        }
      />

      {error && <div className="mb-4"><ErrorNote message={error} /></div>}

      {doc.isLegacy && !doc.hasSignedScan && (
        <p
          className="mb-4 rounded-sm border px-3 py-2 text-[13px]"
          style={{
            borderColor: 'color-mix(in oklab, var(--color-signal) 35%, transparent)',
            background: 'color-mix(in oklab, var(--color-signal) 8%, transparent)',
            color: 'var(--color-signal)',
          }}
        >
          Acta histórica sin escaneo. Suba el original firmado en papel: es el documento que da fe,
          el PDF generado aquí es sólo una reconstrucción.
        </p>
      )}

      {doc.status === 'Voided' && (
        <div className="mb-4">
          <ErrorNote message={`Acta anulada. Motivo: ${doc.voidReason ?? 'no indicado'}`} />
        </div>
      )}

      {/* El vínculo entre la anulada y su reemplazo es lo que hace auditable la corrección:
          la serie cuenta sola qué pasó, sin que nadie tenga que acordarse. */}
      {(doc.replacedByActaId || doc.replacesActaId) && (
        <p
          className="mb-4 flex flex-wrap items-center gap-1.5 rounded-sm border px-3 py-2 text-[13px]"
          style={{ borderColor: 'var(--line)', color: 'var(--text-muted)' }}
        >
          <FileSignature size={14} aria-hidden />
          {doc.replacedByActaId && (
            <>
              Esta acta fue reemplazada por{' '}
              <Link to={`/actas/${doc.replacedByActaId}`} className="font-semibold hover:underline" style={{ color: 'var(--brand)' }}>
                {doc.replacedByActaNumber}
              </Link>
              {doc.replacesActaId && ' · '}
            </>
          )}
          {doc.replacesActaId && (
            <>
              Reemplaza a{' '}
              <Link to={`/actas/${doc.replacesActaId}`} className="font-semibold hover:underline" style={{ color: 'var(--brand)' }}>
                {doc.replacesActaNumber}
              </Link>
            </>
          )}
        </p>
      )}

      <div className="grid gap-4 lg:grid-cols-[1fr_320px]">
        <div className="space-y-4">
          <Panel title="Partes">
            <div className="grid gap-4 px-4 py-4 sm:grid-cols-2">
              <Parte
                rol="Emisor"
                nombre={doc.emitterName}
                cargo={doc.emitterPosition}
                firmadaEn={doc.emitterSignedAt}
                puedeQuitar={!doc.hasSignedScan && doc.status !== 'Voided'}
                quitando={removeSignature.isPending}
                onQuitar={() => removeSignature.mutate(true)}
              />
              <Parte
                rol="Receptor"
                nombre={doc.receiverName}
                cargo={doc.receiverPosition}
                firmadaEn={doc.receiverSignedAt}
                puedeQuitar={!doc.hasSignedScan && doc.status !== 'Voided'}
                quitando={removeSignature.isPending}
                onQuitar={() => removeSignature.mutate(false)}
              />
            </div>

            {/* Sin esta línea el acta parecería decir que alguien se llevó el televisor a su casa. */}
            {doc.locationName && (
              <p className="border-t px-4 py-3 text-[13px]" style={{ borderColor: 'var(--line)' }}>
                <span className="eyebrow">Custodia de área</span>
                <span className="mt-1 block" style={{ color: 'var(--text-muted)' }}>
                  Los equipos quedan en servicio en <strong style={{ color: 'var(--text)' }}>{doc.locationName}</strong>.
                  Quien firma lo hace como responsable del área, no a título personal.
                </span>
              </p>
            )}
          </Panel>

          <Panel title={`Equipos (${doc.items.length})`}>
            <div className="overflow-x-auto">
              <table className="grid-table">
                <thead>
                  <tr><th>#</th><th>Tipo</th><th>Características</th><th>Almacenamiento</th><th>Serie</th><th>Estado</th></tr>
                </thead>
                <tbody>
                  {doc.items.map((item) => (
                    <tr key={item.lineNumber}>
                      <td className="tabular-nums" style={{ color: 'var(--text-muted)' }}>{item.lineNumber}</td>
                      <td>
                        {item.assetId ? (
                          <Link to={`/equipos/${item.assetId}`} className="hover:underline">{item.assetType}</Link>
                        ) : item.assetType}
                        {item.assetTag && <span className="block font-mono text-[11px]" style={{ color: 'var(--text-muted)' }}>{item.assetTag}</span>}
                      </td>
                      <td>{item.characteristics ?? '—'}</td>
                      <td>{item.storage ?? '—'}</td>
                      <td>{item.serialNumber ? <Tag quiet>{item.serialNumber}</Tag> : '—'}</td>
                      <td>{item.condition}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Panel>

          {doc.observations && (
            <Panel title="Observaciones">
              <p className="px-4 py-3 text-[13px] whitespace-pre-wrap">{doc.observations}</p>
            </Panel>
          )}

          <Panel title="Declaración">
            <p className="px-4 py-3 text-[13px] leading-relaxed">{doc.declarationText}</p>
          </Panel>
        </div>

        <div className="space-y-4">
          {canSign && (
            <Panel title="Firmar en pantalla">
              <div className="space-y-5 px-4 py-4">
                <SignatureBlock
                  label={`Firma del emisor — ${doc.emitterName}`}
                  signed={Boolean(doc.emitterSignedAt)}
                  pending={sign.isPending}
                  onDraw={(dataUrl) => sign.mutate({ isEmitter: true, dataUrl })}
                  onSaved={(savedSignatureId) => sign.mutate({ isEmitter: true, savedSignatureId })}
                />
                <SignatureBlock
                  label={`Firma del receptor — ${doc.receiverName}`}
                  signed={Boolean(doc.receiverSignedAt)}
                  pending={sign.isPending}
                  onDraw={(dataUrl) => sign.mutate({ isEmitter: false, dataUrl })}
                  onSaved={(savedSignatureId) => sign.mutate({ isEmitter: false, savedSignatureId })}
                />
              </div>
            </Panel>
          )}

          <Panel title="Acta firmada a mano">
            <div className="px-4 py-4">
              <p className="text-[13px]" style={{ color: 'var(--text-muted)' }}>
                Si la firmaron en papel, suba aquí el escaneo. Queda como la evidencia definitiva del acta.
              </p>
              <input
                ref={fileInput}
                type="file"
                accept=".pdf,.png,.jpg,.jpeg"
                className="hidden"
                onChange={(e) => {
                  const file = e.target.files?.[0]
                  if (file) uploadScan.mutate(file)
                  e.target.value = ''
                }}
              />
              <Button className="mt-3 w-full" onClick={() => fileInput.current?.click()} loading={uploadScan.isPending}>
                <Upload size={14} /> {doc.hasSignedScan ? 'Reemplazar escaneo' : 'Subir escaneo firmado'}
              </Button>
            </div>
          </Panel>

          <Panel title="Mantenimiento">
            <div className="space-y-2 px-4 py-4">
              <Button className="w-full" onClick={() => setEditing(true)} disabled={doc.hasSignedScan || doc.status === 'Voided'}>
                <Pencil size={14} /> Corregir datos del acta
              </Button>

              <Button
                className="w-full"
                onClick={() => sync.mutate()}
                loading={sync.isPending}
                disabled={doc.hasSignedScan || doc.status === 'Voided'}
              >
                <UserCog size={14} /> Traer datos actuales
              </Button>
              <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
                {doc.hasSignedScan
                  ? 'El acta tiene el escaneo firmado en papel; para corregirla hay que anularla y emitir una nueva.'
                  : 'El acta guarda los datos del momento en que se emitió. Si la ficha de la persona o del equipo cambió después, esto los vuelve a copiar. Corregir el contenido descarta las firmas ya registradas.'}
              </p>

              <Button className="w-full" onClick={() => regenerate.mutate()} loading={regenerate.isPending}>
                <RefreshCw size={14} /> Regenerar PDF
              </Button>

              {isCompanyAdmin && doc.status !== 'Voided' && (
                voiding ? (
                  <div className="space-y-2">
                    <Textarea
                      rows={2}
                      placeholder={reissue ? 'Qué estaba mal en esta acta' : 'Motivo de la anulación'}
                      value={voidReason}
                      onChange={(e) => setVoidReason(e.target.value)}
                    />
                    <div className="flex gap-2">
                      <Button className="flex-1" onClick={() => { setVoiding(false); setReissue(false) }}>Cancelar</Button>
                      <Button
                        className="flex-1"
                        variant="danger"
                        loading={voidActa.isPending}
                        disabled={voidReason.trim().length < 4}
                        onClick={() => voidActa.mutate()}
                      >
                        {reissue ? 'Anular y continuar' : 'Anular acta'}
                      </Button>
                    </div>
                    <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
                      {reissue
                        ? 'Se anula esta acta y se abre una nueva con la misma persona, los mismos equipos y las mismas observaciones, para que sólo corrija lo que estaba mal.'
                        : 'Anular revierte el inventario: una entrega libera los equipos y una devolución vuelve a asignarlos.'}
                    </p>
                  </div>
                ) : (
                  <>
                    {/*
                      Un acta emitida no se edita: es un documento numerado. Para corregirla se
                      anula y se emite otra, y la serie queda contando lo que pasó. Esto hace ese
                      camino de dos clics en vez de obligar a rehacer el acta entera a mano.
                    */}
                    <Button className="w-full" onClick={() => { setReissue(true); setVoiding(true) }}>
                      <FileSignature size={14} /> Anular y reemitir
                    </Button>
                    <Button className="w-full" variant="danger" onClick={() => { setReissue(false); setVoiding(true) }}>
                      <Ban size={14} /> Anular acta
                    </Button>
                  </>
                )
              )}

              {session?.user.isSuperAdmin && (
                <p className="pt-1 text-[11px]" style={{ color: 'var(--text-muted)' }}>
                  Emitida {formatDateTime(doc.issuedAt)}
                </p>
              )}
            </div>
          </Panel>
        </div>
      </div>

      {editing && <EditActaDialog acta={doc} onClose={() => setEditing(false)} onSaved={invalidate} />}
    </>
  )
}

/** Una de las dos partes del acta, con su estado de firma. */
function Parte({ rol, nombre, cargo, firmadaEn, puedeQuitar, quitando, onQuitar }: {
  rol: string
  nombre: string
  cargo: string | null
  firmadaEn: string | null
  puedeQuitar: boolean
  quitando: boolean
  onQuitar: () => void
}) {
  return (
    <div>
      <Eyebrow>{rol}</Eyebrow>
      <p className="mt-1 text-[14px] font-bold">{nombre}</p>
      {cargo && <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>{cargo}</p>}

      {firmadaEn ? (
        <div className="mt-1.5 flex flex-wrap items-center gap-2">
          <Badge tone="good" withIcon>Firmó {formatDateTime(firmadaEn)}</Badge>
          {puedeQuitar && (
            <Button onClick={onQuitar} loading={quitando} title={`Quitar la firma del ${rol.toLowerCase()}`}>
              <Eraser size={13} /> Quitar firma
            </Button>
          )}
        </div>
      ) : (
        <p className="mt-1.5 text-[12px]" style={{ color: 'var(--text-muted)' }}>Sin firmar</p>
      )}
    </div>
  )
}

/** Corrección de los campos que se imprimen. Lo que se deja vacío se borra del acta. */
function EditActaDialog({ acta, onClose, onSaved }: { acta: Acta; onClose: () => void; onSaved: () => void }) {
  const [form, setForm] = useState({
    city: acta.city,
    actaDate: acta.actaDate,
    emitterName: acta.emitterName,
    emitterPosition: acta.emitterPosition ?? '',
    receiverName: acta.receiverName,
    receiverPosition: acta.receiverPosition ?? '',
    observations: acta.observations ?? '',
  })
  const [error, setError] = useState<string | null>(null)

  const save = useMutation({
    mutationFn: async () => api.put(`/actas/${acta.id}`, form),
    onSuccess: () => { onSaved(); onClose() },
    onError: (cause) => setError(errorMessage(cause, 'No se pudieron guardar los cambios.')),
  })

  const wasSigned = Boolean(acta.emitterSignedAt || acta.receiverSignedAt)

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center overflow-y-auto bg-black/50 p-4 py-10">
      <div className="panel w-full max-w-xl">
        <header className="border-b px-5 py-4" style={{ borderColor: 'var(--line)' }}>
          <h2 className="text-[17px] font-bold">Corregir el acta {acta.number}</h2>
          <p className="text-[12px]" style={{ color: 'var(--text-muted)' }}>
            Cambia lo que se imprime en el PDF. Los equipos y sus datos no se tocan aquí.
          </p>
        </header>

        <form className="grid gap-4 px-5 py-5 sm:grid-cols-2" onSubmit={(e) => { e.preventDefault(); setError(null); save.mutate() }}>
          <Field label="Emisor" required>
            <Input value={form.emitterName} onChange={(e) => setForm({ ...form, emitterName: e.target.value })} required />
          </Field>
          <Field label="Cargo del emisor">
            <Input value={form.emitterPosition} onChange={(e) => setForm({ ...form, emitterPosition: e.target.value })} />
          </Field>

          <Field label="Receptor" required>
            <Input value={form.receiverName} onChange={(e) => setForm({ ...form, receiverName: e.target.value })} required />
          </Field>
          <Field label="Cargo del receptor">
            <Input value={form.receiverPosition} onChange={(e) => setForm({ ...form, receiverPosition: e.target.value })} />
          </Field>

          <Field label="Ciudad">
            <Input value={form.city} onChange={(e) => setForm({ ...form, city: e.target.value })} />
          </Field>
          <Field label="Fecha del acta">
            <Input type="date" value={form.actaDate} onChange={(e) => setForm({ ...form, actaDate: e.target.value })} />
          </Field>

          <div className="sm:col-span-2">
            <Field label="Observaciones">
              <Textarea rows={3} value={form.observations} onChange={(e) => setForm({ ...form, observations: e.target.value })} />
            </Field>
          </div>

          {wasSigned && (
            <div className="sm:col-span-2">
              <p
                className="rounded-sm border px-3 py-2 text-[13px]"
                style={{
                  borderColor: 'color-mix(in oklab, var(--color-signal) 35%, transparent)',
                  background: 'color-mix(in oklab, var(--color-signal) 8%, transparent)',
                  color: 'var(--color-signal)',
                }}
              >
                Esta acta ya tiene firmas registradas. Al guardar se descartan, porque nadie debe
                quedar firmando un texto distinto del que vio. Habrá que volver a firmarla.
              </p>
            </div>
          )}

          {error && <div className="sm:col-span-2"><ErrorNote message={error} /></div>}

          <div className="flex justify-end gap-2 sm:col-span-2">
            <Button type="button" onClick={onClose}>Cancelar</Button>
            <Button type="submit" variant="primary" loading={save.isPending}>Guardar y regenerar PDF</Button>
          </div>
        </form>
      </div>
    </div>
  )
}

/**
 * Cada parte firma de una de dos formas: eligiendo una rúbrica ya guardada del departamento
 * de TI —el caso habitual del emisor— o dibujándola en el momento, que es lo que hace quien recibe.
 */
function SignatureBlock({ label, signed, pending, onDraw, onSaved }: {
  label: string
  signed: boolean
  pending: boolean
  onDraw: (dataUrl: string) => void
  onSaved: (savedSignatureId: string) => void
}) {
  const savedSignatures = useSavedSignatures()
  const hasSaved = (savedSignatures.data?.length ?? 0) > 0
  const [mode, setMode] = useState<'saved' | 'draw'>(hasSaved ? 'saved' : 'draw')
  const [dataUrl, setDataUrl] = useState<string | null>(null)
  const [pickedId, setPickedId] = useState<string | null>(null)

  if (signed) {
    return (
      <div>
        <Eyebrow>{label}</Eyebrow>
        <p className="mt-1"><Badge tone="good" withIcon>Firmada</Badge></p>
      </div>
    )
  }

  return (
    <div>
      <Eyebrow>{label}</Eyebrow>

      {hasSaved && (
        <div className="mt-1.5 inline-flex rounded-sm border p-0.5" style={{ borderColor: 'var(--line)' }} role="tablist">
          {([['saved', 'Firma guardada'], ['draw', 'Dibujar ahora']] as const).map(([value, text]) => (
            <button
              key={value}
              type="button"
              role="tab"
              aria-selected={mode === value}
              onClick={() => setMode(value)}
              className="rounded-sm px-2.5 py-1 text-[12px] font-semibold transition-colors"
              style={mode === value ? { background: 'var(--brand)', color: '#fff' } : { color: 'var(--text-muted)' }}
            >
              {text}
            </button>
          ))}
        </div>
      )}

      {mode === 'saved' && hasSaved ? (
        <>
          <div className="mt-2">
            <SignaturePicker value={pickedId} onChange={setPickedId} />
          </div>
          <Button
            className="mt-2 w-full"
            variant="primary"
            disabled={!pickedId}
            loading={pending}
            onClick={() => pickedId && onSaved(pickedId)}
          >
            Firmar con la firma elegida
          </Button>
        </>
      ) : (
        <>
          <div className="mt-2">
            <SignaturePad label="" onChange={setDataUrl} />
          </div>
          <Button
            className="mt-2 w-full"
            variant="primary"
            disabled={!dataUrl}
            loading={pending}
            onClick={() => dataUrl && onDraw(dataUrl)}
          >
            Guardar firma
          </Button>
        </>
      )}
    </div>
  )
}

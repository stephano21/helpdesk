import { useEffect, useRef, useState } from 'react'
import { useTheme } from '../lib/theme'
import { Button } from './ui'

/**
 * Captura de firma manuscrita. Devuelve un PNG en data URL con fondo transparente,
 * que es lo que el backend inserta en el PDF del acta.
 */
/**
 * Exporta sólo el trazo, recortando el lienzo vacío que lo rodea.
 *
 * Guardar el lienzo entero daba PNG larguísimos (2080×280, más de 7:1) que luego no cabían en la
 * columna de firmas del acta y rompían la maquetación del PDF. Recortado, la rúbrica conserva su
 * proporción real, se imprime centrada y del tamaño correcto.
 */
function exportTrimmed(canvas: HTMLCanvasElement): string {
  const context = canvas.getContext('2d')
  if (!context) return canvas.toDataURL('image/png')

  const { width, height } = canvas
  const { data } = context.getImageData(0, 0, width, height)

  let minX = width, minY = height, maxX = -1, maxY = -1
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      // Sólo interesa el canal alfa: el fondo es transparente.
      if (data[(y * width + x) * 4 + 3] === 0) continue
      if (x < minX) minX = x
      if (x > maxX) maxX = x
      if (y < minY) minY = y
      if (y > maxY) maxY = y
    }
  }

  if (maxX < 0) return canvas.toDataURL('image/png')

  // Un poco de aire alrededor para que el trazo no quede pegado al borde.
  const padding = Math.round(Math.min(width, height) * 0.04)
  const x0 = Math.max(0, minX - padding)
  const y0 = Math.max(0, minY - padding)
  const cropWidth = Math.min(width, maxX + padding) - x0
  const cropHeight = Math.min(height, maxY + padding) - y0

  const output = document.createElement('canvas')
  output.width = cropWidth
  output.height = cropHeight
  const target = output.getContext('2d')
  if (!target) return canvas.toDataURL('image/png')

  target.drawImage(canvas, x0, y0, cropWidth, cropHeight, 0, 0, cropWidth, cropHeight)

  // En modo oscuro el trazo se dibuja claro para poder verlo, pero el acta se imprime sobre
  // papel blanco: la tinta se normaliza a oscuro conservando la transparencia del fondo.
  const image = target.getImageData(0, 0, cropWidth, cropHeight)
  for (let i = 0; i < image.data.length; i += 4) {
    if (image.data[i + 3] === 0) continue
    image.data[i] = 0x10
    image.data[i + 1] = 0x13
    image.data[i + 2] = 0x19
  }
  target.putImageData(image, 0, 0)

  return output.toDataURL('image/png')
}

export function SignaturePad({ onChange, label }: { onChange: (dataUrl: string | null) => void; label: string }) {
  const { resolved } = useTheme()
  const isDark = resolved === 'dark'
  const canvasRef = useRef<HTMLCanvasElement>(null)
  const drawing = useRef(false)
  const [hasInk, setHasInk] = useState(false)

  useEffect(() => {
    const canvas = canvasRef.current
    if (!canvas) return

    // Se dibuja a la resolución del dispositivo para que el trazo no salga pixelado en el PDF.
    const ratio = window.devicePixelRatio || 1
    const rect = canvas.getBoundingClientRect()
    canvas.width = rect.width * ratio
    canvas.height = rect.height * ratio

    const context = canvas.getContext('2d')
    if (!context) return
    context.scale(ratio, ratio)
    context.lineWidth = 2
    context.lineCap = 'round'
    context.lineJoin = 'round'
    // Se dibuja con un color que contraste con el tema; al exportar se reescribe a tinta oscura.
    context.strokeStyle = isDark ? '#F2F4F7' : '#101319'
  }, [isDark])

  function pointerPosition(event: React.PointerEvent<HTMLCanvasElement>) {
    const rect = event.currentTarget.getBoundingClientRect()
    return { x: event.clientX - rect.left, y: event.clientY - rect.top }
  }

  function start(event: React.PointerEvent<HTMLCanvasElement>) {
    event.currentTarget.setPointerCapture(event.pointerId)
    const context = canvasRef.current?.getContext('2d')
    if (!context) return

    const { x, y } = pointerPosition(event)
    context.beginPath()
    context.moveTo(x, y)
    drawing.current = true
  }

  function move(event: React.PointerEvent<HTMLCanvasElement>) {
    if (!drawing.current) return
    const context = canvasRef.current?.getContext('2d')
    if (!context) return

    const { x, y } = pointerPosition(event)
    context.lineTo(x, y)
    context.stroke()
    if (!hasInk) setHasInk(true)
  }

  function end() {
    if (!drawing.current) return
    drawing.current = false
    const canvas = canvasRef.current
    if (canvas && hasInk) onChange(exportTrimmed(canvas))
  }

  function clear() {
    const canvas = canvasRef.current
    const context = canvas?.getContext('2d')
    if (!canvas || !context) return

    context.clearRect(0, 0, canvas.width, canvas.height)
    setHasInk(false)
    onChange(null)
  }

  return (
    <div>
      <div className="flex items-center justify-between">
        <span className="eyebrow">{label}</span>
        <Button type="button" variant="ghost" onClick={clear} disabled={!hasInk}>Borrar</Button>
      </div>
      <canvas
        ref={canvasRef}
        onPointerDown={start}
        onPointerMove={move}
        onPointerUp={end}
        onPointerLeave={end}
        className="mt-1.5 w-full touch-none rounded-sm border"
        style={{ height: 140, borderColor: 'var(--line)', background: 'var(--signature-surface)', cursor: 'crosshair' }}
      />
      <p className="mt-1 text-[12px]" style={{ color: 'var(--text-muted)' }}>
        Firme con el dedo, un lápiz digital o el mouse.
      </p>
    </div>
  )
}

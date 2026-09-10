import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { useAuth } from '../lib/auth'
import { errorMessage } from '../lib/api'
import { Button, ErrorNote, Field, Input } from '../components/ui'
import { ThemeToggle } from '../components/ThemeToggle'

export default function LoginPage() {
  const { login } = useAuth()
  const navigate = useNavigate()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function handleSubmit(event: React.FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await login(email, password)
      navigate('/', { replace: true })
    } catch (cause) {
      setError(errorMessage(cause, 'No se pudo iniciar sesión.'))
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="grid min-h-screen lg:grid-cols-[1.1fr_1fr]">
      {/* La portada muestra lo que el sistema realmente produce: un acta numerada. */}
      <section className="relative hidden flex-col justify-between p-12 lg:flex" style={{ background: 'var(--rail)', color: 'var(--rail-text)' }}>
        <p className="eyebrow" style={{ color: 'var(--rail-muted)' }}>Custodia de equipos y mesa de ayuda</p>

        <div>
          <div className="max-w-md rounded-sm p-7" style={{ background: 'rgba(255,255,255,0.04)', border: '1px solid rgba(255,255,255,0.08)' }}>
            <p className="font-mono text-[12px] tracking-widest" style={{ color: '#F5B841' }}>N.º ACT-IC-000-001</p>
            <h2 className="mt-4 text-[22px] font-extrabold leading-snug text-white">
              Acta de entrega y recepción de equipos informáticos
            </h2>
            <dl className="mt-6 space-y-2 text-[13px]">
              {[
                ['Emisor', 'Departamento IT'],
                ['Receptor', 'La persona que recibe'],
                ['Equipos', 'Laptop · Teclado · Monitor'],
              ].map(([term, value]) => (
                <div key={term} className="flex gap-3 border-b pb-2" style={{ borderColor: 'rgba(255,255,255,0.08)' }}>
                  <dt className="w-24 shrink-0" style={{ color: 'var(--rail-muted)' }}>{term}</dt>
                  <dd className="text-white">{value}</dd>
                </div>
              ))}
            </dl>
          </div>

          <p className="mt-7 max-w-md text-[14px]" style={{ color: 'var(--rail-muted)' }}>
            Cada equipo tiene un dueño en cada momento, y cada cambio de manos deja un acta firmada.
            Esa cadena es lo que el sistema guarda.
          </p>
        </div>

        <p className="text-[12px]" style={{ color: 'var(--rail-muted)' }}>Guayaquil · Ecuador</p>
      </section>

      <section className="relative flex items-center justify-center p-6">
        <div className="absolute right-6 top-6">
          <ThemeToggle />
        </div>

        <form onSubmit={handleSubmit} className="w-full max-w-sm">
          <p className="eyebrow">Ingreso</p>
          <h1 className="mt-1 text-[28px] font-extrabold">Custodia</h1>
          <p className="mt-1 text-[13px]" style={{ color: 'var(--text-muted)' }}>
            Use el correo con el que su administrador dio de alta la cuenta.
          </p>

          <div className="mt-7 space-y-4">
            <Field label="Correo" required>
              <Input
                type="email"
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                autoComplete="username"
                required
                autoFocus
              />
            </Field>

            <Field label="Contraseña" required>
              <Input
                type="password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                autoComplete="current-password"
                required
              />
            </Field>

            {error && <ErrorNote message={error} />}

            <Button type="submit" variant="primary" loading={busy} className="w-full">
              Entrar
            </Button>
          </div>
        </form>
      </section>
    </div>
  )
}

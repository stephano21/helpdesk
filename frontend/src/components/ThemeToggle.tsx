import { Monitor, Moon, Sun } from 'lucide-react'
import { useTheme, type ThemePreference } from '../lib/theme'

const options: { value: ThemePreference; label: string; icon: typeof Sun }[] = [
  { value: 'light', label: 'Claro', icon: Sun },
  { value: 'dark', label: 'Oscuro', icon: Moon },
  { value: 'system', label: 'Automático', icon: Monitor },
]

/**
 * Selector de tema. «Automático» sigue al sistema; las otras dos lo fijan y la elección
 * se recuerda en este navegador.
 */
export function ThemeToggle({ tone = 'panel' }: { tone?: 'panel' | 'rail' }) {
  const { preference, setPreference } = useTheme()
  const onRail = tone === 'rail'

  return (
    <div
      role="radiogroup"
      aria-label="Tema de la interfaz"
      className="inline-flex rounded-sm border p-0.5"
      style={{
        borderColor: onRail ? 'rgba(255,255,255,0.12)' : 'var(--line)',
        background: onRail ? 'rgba(255,255,255,0.04)' : 'var(--panel)',
      }}
    >
      {options.map((option) => {
        const active = preference === option.value
        return (
          <button
            key={option.value}
            type="button"
            role="radio"
            aria-checked={active}
            title={option.label}
            onClick={() => setPreference(option.value)}
            className="flex items-center justify-center rounded-sm px-2 py-1 transition-colors"
            style={
              active
                ? { background: 'var(--brand)', color: '#fff' }
                : { color: onRail ? 'var(--rail-muted)' : 'var(--text-muted)' }
            }
          >
            <option.icon size={14} aria-hidden />
            <span className="sr-only">{option.label}</span>
          </button>
        )
      })}
    </div>
  )
}

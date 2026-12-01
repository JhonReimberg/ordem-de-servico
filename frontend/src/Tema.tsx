import { useState } from 'react'

type Tema = 'claro' | 'escuro'

/** Alterna claro/escuro. O tema inicial (salvo ou o do sistema) é aplicado no index.html, antes do React. */
export default function TrocarTema() {
  const [tema, setTema] = useState<Tema>(() => (document.documentElement.dataset.tema === 'escuro' ? 'escuro' : 'claro'))

  function trocar() {
    const novo: Tema = tema === 'escuro' ? 'claro' : 'escuro'
    document.documentElement.dataset.tema = novo
    try {
      localStorage.setItem('tema', novo)
    } catch {
      // Navegação privada ou armazenamento bloqueado: o tema vale só até recarregar.
    }
    setTema(novo)
  }

  return (
    <button type="button" className="secundario tema" onClick={trocar}>
      <svg width="16" height="16" viewBox="0 0 16 16" aria-hidden="true">
        {tema === 'escuro' ? (
          <circle cx="8" cy="8" r="3.5" fill="currentColor" />
        ) : (
          <path d="M10.5 1.5a6.5 6.5 0 1 0 4 11.2A5.5 5.5 0 0 1 10.5 1.5z" fill="currentColor" />
        )}
      </svg>
      {tema === 'escuro' ? 'Modo claro' : 'Modo escuro'}
    </button>
  )
}

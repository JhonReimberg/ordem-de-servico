import { useEffect, useId, useRef, type ReactNode } from 'react'

/**
 * Janela por cima da página com o <dialog> nativo: Esc fecha, o foco fica preso dentro
 * e volta sozinho para o botão que abriu. Renderize só quando estiver aberta.
 */
export default function Janela({ titulo, aoFechar, children }: { titulo: string; aoFechar: () => void; children: ReactNode }) {
  const ref = useRef<HTMLDialogElement>(null)
  const id = useId()

  useEffect(() => {
    const dialogo = ref.current!
    dialogo.showModal()
    return () => dialogo.close()
  }, [])

  return (
    <dialog
      ref={ref}
      className="janela"
      aria-labelledby={id}
      onCancel={(e) => {
        e.preventDefault() // quem fecha é o React (desmontando), não o navegador
        aoFechar()
      }}
      // Clique no fundo escuro (fora do conteúdo) fecha.
      onClick={(e) => e.target === e.currentTarget && aoFechar()}
    >
      <div className="janela-corpo">
        <header className="janela-topo">
          <h2 id={id}>{titulo}</h2>
          <button type="button" className="link fechar" aria-label="Fechar" onClick={aoFechar}>
            ✕
          </button>
        </header>
        {children}
      </div>
    </dialog>
  )
}

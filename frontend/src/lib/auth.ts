import { createContext, useContext, useEffect, useRef } from 'react'
import type { Papel, Usuario } from './types'

type Sessao = { usuario: Usuario; sair: () => void }

export const SessaoContext = createContext<Sessao | null>(null)

/** Usuário logado. Só é usado dentro do layout autenticado. */
export function useSessao(): Sessao {
  const sessao = useContext(SessaoContext)
  if (!sessao) throw new Error('useSessao fora do layout autenticado')
  return sessao
}

/** Título da aba por página (leitores de tela anunciam a troca). */
export function useTitulo(titulo: string) {
  useEffect(() => {
    document.title = `${titulo}: Ordem de Serviço`
  }, [titulo])
}

/** Ao fechar um formulário leva o foco ao h1 (senão ele cai no body com o form desmontado). Não rouba foco na montagem. */
export function useFocoAoFechar(aberto: boolean) {
  const ref = useRef<HTMLHeadingElement>(null)
  const antes = useRef(aberto)
  useEffect(() => {
    if (antes.current && !aberto) ref.current?.focus()
    antes.current = aberto
  }, [aberto])
  return ref
}

/** Só para esconder botões: quem decide a permissão de verdade é a API. */
export const temPapel = (usuario: Usuario, ...papeis: Papel[]) =>
  usuario.papel === 'Admin' || papeis.includes(usuario.papel)

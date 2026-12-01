// Único ponto de acesso à API. O login é um cookie HttpOnly: nenhum token passa pelo JavaScript.
import { useEffect, useReducer, useState } from 'react'

export class ApiError extends Error {
  status: number
  constructor(message: string, status: number) {
    super(message)
    this.status = status
  }
}

let aoPerderSessao: () => void = () => {}

export function quandoPerderSessao(handler: () => void) {
  aoPerderSessao = handler
}

// TypedResults.Problem("texto") põe a mensagem em detail; o handler de exceções põe em title.
type Problem = { title?: string; detail?: string; errors?: Record<string, string[]> }

async function paraErro(res: Response): Promise<ApiError> {
  const problem: Problem | null = await res.json().catch(() => null)
  const mensagem =
    res.status === 403
      ? 'Você não tem permissão para esta ação.'
      : res.status === 429
        ? (problem?.detail ?? 'Muitas tentativas. Aguarde um minuto e tente de novo.')
        : problem?.errors
          ? Object.values(problem.errors).flat().join(' ')
          : (problem?.detail ?? problem?.title)
  return new ApiError(mensagem || 'Algo deu errado. Tente novamente.', res.status)
}

export async function api<T = void>(path: string, method = 'GET', body?: unknown): Promise<T> {
  let res: Response
  try {
    res = await fetch(`/api${path}`, {
      method,
      headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
  } catch {
    throw new ApiError('Sem conexão com o servidor. Verifique a internet e tente de novo.', 0)
  }
  if (res.status === 401 && !path.startsWith('/auth/')) aoPerderSessao()
  if (!res.ok) throw await paraErro(res)
  if (res.status === 204) return undefined as T
  return res.json() as Promise<T>
}

/**
 * GET com espera de 250 ms (a pessoa ainda digitando) que descarta respostas atrasadas de buscas antigas.
 * url null = não buscar. recarregar() busca de novo a mesma url (ex.: depois de salvar).
 */
export function useBusca<T>(url: string | null, inicial: T) {
  const [dados, setDados] = useState(inicial)
  const [urlDados, setUrlDados] = useState<string | null>(null)
  const [erro, setErro] = useState('')
  const [versao, recarregar] = useReducer((n: number) => n + 1, 0)

  useEffect(() => {
    if (!url) return
    let vivo = true
    const t = setTimeout(() => {
      api<T>(url).then(
        (r) => {
          if (!vivo) return
          setDados(r)
          setUrlDados(url)
          setErro('')
        },
        (e) => vivo && setErro(mensagemDe(e)),
      )
    }, 250)
    return () => {
      vivo = false
      clearTimeout(t)
    }
  }, [url, versao])

  // pronto = os dados já são desta url (enquanto a nova busca não volta, dados ainda são da anterior).
  return { dados, pronto: urlDados === url, erro, recarregar }
}

export const mensagemDe =(e: unknown) => (e instanceof Error ? e.message : 'Algo deu errado. Tente novamente.')

const moeda = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' })
export const brl = (valor: number) => moeda.format(valor)

export const dataHora = (iso: string) =>
  new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })

export const numeroOs = (n: number) => `OS-${String(n).padStart(6, '0')}`

export const digitos = (s: string) => s.replace(/\D/g, '')

export type TipoDocumento = 'cpf' | 'cnpj'

/** Máscara progressiva enquanto digita: 000.000.000-00 (CPF) ou 00.000.000/0000-00 (CNPJ). */
export function formatarDocumento(valor: string, tipo: TipoDocumento) {
  const d = digitos(valor).slice(0, tipo === 'cpf' ? 11 : 14)
  return tipo === 'cpf'
    ? d.replace(/(\d{3})(\d)/, '$1.$2').replace(/(\d{3})(\d)/, '$1.$2').replace(/(\d{3})(\d{1,2})$/, '$1-$2')
    : d
        .replace(/(\d{2})(\d)/, '$1.$2')
        .replace(/(\d{3})(\d)/, '$1.$2')
        .replace(/(\d{3})(\d)/, '$1/$2')
        .replace(/(\d{4})(\d{1,2})$/, '$1-$2')
}

/** Documento gravado (só dígitos) já formatado; o tipo sai do tamanho. */
export const documentoFormatado = (d: string) => formatarDocumento(d, d.length === 14 ? 'cnpj' : 'cpf')

export const formatarCep = (valor: string) => digitos(valor).slice(0, 8).replace(/(\d{5})(\d)/, '$1-$2')

type ComEndereco = {
  logradouro: string | null
  numero: string | null
  complemento: string | null
  bairro: string | null
  cidade: string | null
  uf: string | null
  cep: string | null
}

/** "Rua X, 100 - apto 2 - Bairro - Cidade/UF - 13400-000", pulando o que estiver vazio. */
export function enderecoCompleto(c: ComEndereco) {
  const rua = [c.logradouro, c.numero].filter(Boolean).join(', ')
  const cidade = [c.cidade, c.uf].filter(Boolean).join('/')
  return [rua, c.complemento, c.bairro, cidade, c.cep && formatarCep(c.cep)].filter(Boolean).join(' - ')
}

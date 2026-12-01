import { useState, type FormEvent } from 'react'
import Janela from '../Janela'
import { mensagemDe, useBusca } from '../lib/api'
import type { Cliente, DadosOrdem, Ordem } from '../lib/types'
import ClienteForm from './ClienteForm'

const TIPOS = ['Celular', 'Notebook', 'Desktop', 'Tablet', 'Videogame', 'Outro']

/** Dados de entrada da OS (cliente, aparelho, defeito). Usado para abrir (na janela Nova OS) e para corrigir. */
export default function DadosOrdemForm({
  inicial,
  rotulo,
  aoSalvar,
  aoCancelar,
}: {
  inicial?: Ordem
  rotulo: string
  aoSalvar: (dados: DadosOrdem) => Promise<void>
  aoCancelar: () => void
}) {
  const [busca, setBusca] = useState('')
  const buscando = busca.trim() !== ''
  const {
    dados: resultados,
    pronto,
    erro: erroBusca,
  } = useBusca<Cliente[]>(buscando ? `/clientes?busca=${encodeURIComponent(busca.trim())}` : null, [])
  const [escolhidoId, setEscolhidoId] = useState<number | null>(inicial?.cliente.id ?? null)
  const [novoCliente, setNovoCliente] = useState(false)
  const [erro, setErro] = useState('')
  const [enviando, setEnviando] = useState(false)
  // A lista mostra só quem bate com a busca. Seleção automática: fica o que a pessoa escolheu
  // se ainda está na lista; senão o primeiro resultado; sem resultado, ninguém.
  const opcoes = buscando ? (pronto ? resultados : []) : inicial ? [inicial.cliente] : []
  const selecionado = opcoes.find((c) => c.id === escolhidoId) ?? opcoes[0] ?? null
  const vazio = !buscando ? 'Busque um cliente acima' : pronto ? 'Nenhum cliente encontrado' : 'Buscando…'

  async function salvar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    if (!selecionado) return
    const f = new FormData(e.currentTarget)
    const texto = (nome: string) => String(f.get(nome) ?? '').trim()
    setEnviando(true)
    setErro('')
    try {
      await aoSalvar({
        clienteId: selecionado.id,
        aparelhoTipo: texto('aparelhoTipo'),
        marca: texto('marca'),
        modelo: texto('modelo'),
        numeroSerie: texto('numeroSerie') || null,
        defeito: texto('defeito'),
      })
    } catch (err) {
      setErro(mensagemDe(err))
    } finally {
      setEnviando(false)
    }
  }

  return (
    <>
      <form className="formulario" onSubmit={salvar}>
        <fieldset>
          <legend>Cliente</legend>
          <label>
            Buscar cliente
            <input
              type="search"
              autoFocus
              value={busca}
              onChange={(e) => setBusca(e.target.value)}
              placeholder="Nome, telefone ou documento"
            />
          </label>
          <label>
            Cliente selecionado
            <select required value={selecionado?.id ?? ''} onChange={(e) => setEscolhidoId(Number(e.target.value))}>
              {opcoes.length === 0 && (
                <option value="" disabled>
                  {vazio}
                </option>
              )}
              {opcoes.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.nome} — {c.telefone}
                </option>
              ))}
            </select>
          </label>
          <div className="alinhar-base">
            <button type="button" className="secundario" onClick={() => setNovoCliente(true)}>
              + Novo cliente
            </button>
          </div>
        </fieldset>

        <fieldset>
          <legend>Aparelho</legend>
          <label>
            Tipo
            <select name="aparelhoTipo" required defaultValue={inicial?.aparelhoTipo ?? 'Celular'}>
              {TIPOS.map((t) => (
                <option key={t}>{t}</option>
              ))}
            </select>
          </label>
          <label>
            Marca
            <input name="marca" required maxLength={60} defaultValue={inicial?.marca} />
          </label>
          <label>
            Modelo
            <input name="modelo" required maxLength={80} defaultValue={inicial?.modelo} />
          </label>
          <label>
            Nº de série / IMEI
            <input name="numeroSerie" maxLength={80} defaultValue={inicial?.numeroSerie ?? ''} />
          </label>
          <label className="largo">
            Defeito relatado pelo cliente
            <textarea name="defeito" required maxLength={2000} rows={3} defaultValue={inicial?.defeito} />
          </label>
        </fieldset>

        {(erro || erroBusca) && (
          <p className="erro largo" role="alert">
            {erro || erroBusca}
          </p>
        )}
        <div className="largo rodape-form">
          <span />
          <div className="acoes">
            <button type="button" className="link" onClick={aoCancelar}>
              Cancelar
            </button>
            <button type="submit" disabled={enviando}>
              {enviando ? 'Salvando…' : rotulo}
            </button>
          </div>
        </div>
      </form>

      {/* Fora do <form>: formulário dentro de formulário não é HTML válido. */}
      {novoCliente && (
        <Janela titulo="Novo cliente" aoFechar={() => setNovoCliente(false)}>
          <ClienteForm
            aoCancelar={() => setNovoCliente(false)}
            aoSalvo={(cliente) => {
              // A busca pelo nome traz o cliente novo, e ele já fica selecionado.
              setBusca(cliente.nome)
              setEscolhidoId(cliente.id)
              setNovoCliente(false)
            }}
          />
        </Janela>
      )}
    </>
  )
}

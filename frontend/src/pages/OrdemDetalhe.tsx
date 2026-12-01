import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { useParams } from 'react-router'
import { api, brl, dataHora, documentoFormatado, enderecoCompleto, mensagemDe, numeroOs } from '../lib/api'
import { temPapel, useFocoAoFechar, useSessao, useTitulo } from '../lib/auth'
import {
  rotuloPagamento,
  rotuloStatus,
  type FormaPagamento,
  type Ordem,
  type Papel,
  type Pessoa,
  type StatusOs,
} from '../lib/types'
import DadosOrdemForm from './DadosOrdemForm'

// Espelho da tabela da API, só para mostrar os botões certos (a API valida de novo).
const proximos: Record<StatusOs, StatusOs[]> = {
  Aberta: ['EmAndamento', 'Cancelada'],
  EmAndamento: ['Pronta', 'Cancelada'],
  Pronta: ['Entregue', 'EmAndamento', 'Cancelada'],
  Entregue: [],
  Cancelada: [],
}
const quemMove: Record<StatusOs, Papel> = {
  Aberta: 'Admin',
  EmAndamento: 'Tecnico',
  Pronta: 'Tecnico',
  Entregue: 'Atendente',
  Cancelada: 'Atendente',
}
const rotuloAcao = (de: StatusOs, para: StatusOs) =>
  ({
    Aberta: '',
    EmAndamento: de === 'Pronta' ? 'Voltar para a bancada' : 'Iniciar conserto',
    Pronta: 'Marcar como pronta',
    Entregue: 'Entregar ao cliente',
    Cancelada: 'Cancelar OS',
  })[para]

type Modo = 'ver' | 'dados' | 'diagnostico' | 'entrega'

const ETAPAS: StatusOs[] = ['Aberta', 'EmAndamento', 'Pronta', 'Entregue']

export default function OrdemDetalhe() {
  const { id } = useParams()
  const { usuario } = useSessao()
  const [os, setOs] = useState<Ordem>()
  const [modo, setModo] = useState<Modo>('ver')
  const [erro, setErro] = useState('')

  const carregar = useCallback(() => {
    api<Ordem>(`/ordens/${id}`).then(setOs, (e) => setErro(mensagemDe(e)))
  }, [id])
  useEffect(carregar, [carregar])
  useTitulo(os ? numeroOs(os.numero) : 'Ordem de serviço')
  const h1 = useFocoAoFechar(modo !== 'ver')

  if (!os) return erro ? <p className="erro" role="alert">{erro}</p> : <p>Carregando…</p>

  const fechada = os.status === 'Entregue' || os.status === 'Cancelada'

  /** Toda gravação manda a versão lida; em qualquer erro (ex.: 409) fecha o formulário e recarrega a OS. */
  async function gravar(acao: () => Promise<Ordem>) {
    setErro('')
    try {
      setOs(await acao())
      setModo('ver')
    } catch (e) {
      // Fecha o formulário: reenviar dados velhos com a versão nova apagaria a alteração do colega.
      setModo('ver')
      setErro(mensagemDe(e))
      carregar()
    }
  }

  function mudarStatus(novo: StatusOs) {
    // Entregar pede pagamento, quem atendeu e a data: abre o formulário em vez de mudar direto.
    if (novo === 'Entregue') return setModo('entrega')
    if (novo === 'Cancelada' && !window.confirm('Cancelar esta OS? Não dá para desfazer.')) return
    void gravar(() => api<Ordem>(`/ordens/${os!.id}/status`, 'POST', { versao: os!.versao, novo }))
  }

  return (
    <article className="os">
      <header className="so-imprimir cabecalho-impressao">
        <h1>Ordem de Serviço {numeroOs(os.numero)}</h1>
      </header>

      <div className="titulo nao-imprimir">
        <h1 ref={h1} tabIndex={-1}>
          {numeroOs(os.numero)} <span className={`status status-${os.status}`}>{rotuloStatus[os.status]}</span>
        </h1>
        <div className="acoes">
          {proximos[os.status]
            .filter((s) => temPapel(usuario, quemMove[s]) && modo !== 'entrega')
            .map((s) => (
              <button key={s} type="button" className={s === 'Cancelada' ? 'perigo' : ''} onClick={() => mudarStatus(s)}>
                {rotuloAcao(os.status, s)}
              </button>
            ))}
          <button type="button" className="secundario" onClick={() => window.print()}>
            Imprimir / PDF
          </button>
        </div>
      </div>

      <p className="meta">
        <span className="so-imprimir">Status: {rotuloStatus[os.status]} · </span>
        Aberta em {dataHora(os.criadaEm)}
        {os.entregueEm && <> · Entregue em {dataHora(os.entregueEm)}</>}
      </p>

      <ol className="etapas nao-imprimir" aria-label="Andamento do conserto">
        {os.status === 'Cancelada' ? (
          <li className="cancelada" aria-current="step">
            Cancelada
          </li>
        ) : (
          ETAPAS.map((s, i) => {
            // Entregue é o fim: todas as etapas ficam concluídas.
            const atual = os.status === 'Entregue' ? ETAPAS.length : ETAPAS.indexOf(os.status)
            return (
              <li key={s} className={i < atual ? 'feita' : i === atual ? 'atual' : ''} aria-current={i === atual ? 'step' : undefined}>
                {rotuloStatus[s]}
              </li>
            )
          })
        )}
      </ol>

      {erro && <p className="erro nao-imprimir" role="alert">{erro}</p>}

      {modo === 'entrega' && (
        <EntregaForm
          os={os}
          usuarioId={usuario.id}
          aoCancelar={() => setModo('ver')}
          aoSalvar={(corpo) => gravar(() => api<Ordem>(`/ordens/${os.id}/entrega`, 'POST', corpo))}
        />
      )}

      {os.status === 'Entregue' && (
        <section className="cartao">
          <h2>Entrega</h2>
          <dl className="campos">
            <dt>Entregue em</dt>
            <dd>{os.entregueEm ? dataHora(os.entregueEm) : '—'}</dd>
            <dt>Pagamento</dt>
            <dd>{os.formaPagamento ? rotuloPagamento[os.formaPagamento] : '—'}</dd>
            <dt>Atendido por</dt>
            <dd>{os.entreguePor?.nome ?? '—'}</dd>
            <dt>Valor</dt>
            <dd className="codigo">{brl(os.total)}</dd>
          </dl>
        </section>
      )}

      <section className="cartao">
        <div className="titulo">
          <h2>Cliente e aparelho</h2>
          {!fechada && temPapel(usuario, 'Atendente') && modo === 'ver' && (
            <button type="button" className="secundario nao-imprimir" onClick={() => setModo('dados')}>
              Corrigir dados
            </button>
          )}
        </div>
        {modo === 'dados' ? (
          <DadosOrdemForm
            inicial={os}
            rotulo="Salvar dados"
            aoCancelar={() => setModo('ver')}
            aoSalvar={(dados) => gravar(() => api<Ordem>(`/ordens/${os.id}`, 'PUT', { versao: os.versao, dados }))}
          />
        ) : (
          <dl className="campos">
            <dt>Cliente</dt>
            <dd>{os.cliente.nome}</dd>
            <dt>Telefone</dt>
            <dd>{os.cliente.telefone}</dd>
            {os.cliente.documento && (
              <>
                <dt>{os.cliente.documento.length === 14 ? 'CNPJ' : 'CPF'}</dt>
                <dd className="codigo">{documentoFormatado(os.cliente.documento)}</dd>
              </>
            )}
            {enderecoCompleto(os.cliente) && (
              <>
                <dt>Endereço</dt>
                <dd>{enderecoCompleto(os.cliente)}</dd>
              </>
            )}
            <dt>Aparelho</dt>
            <dd>
              {os.aparelhoTipo} {os.marca} {os.modelo}
            </dd>
            {os.numeroSerie && (
              <>
                <dt>Nº de série</dt>
                <dd>{os.numeroSerie}</dd>
              </>
            )}
            <dt>Defeito relatado</dt>
            <dd className="texto">{os.defeito}</dd>
          </dl>
        )}
      </section>

      <section className="cartao">
        <div className="titulo">
          <h2>Diagnóstico e orçamento</h2>
          {!fechada && temPapel(usuario, 'Tecnico') && modo === 'ver' && (
            <button type="button" className="secundario nao-imprimir" onClick={() => setModo('diagnostico')}>
              Editar diagnóstico
            </button>
          )}
        </div>
        {modo === 'diagnostico' ? (
          <DiagnosticoForm
            os={os}
            aoCancelar={() => setModo('ver')}
            aoSalvar={(corpo) => gravar(() => api<Ordem>(`/ordens/${os.id}/diagnostico`, 'PUT', corpo))}
          />
        ) : (
          <>
            <dl className="campos">
              <dt>Técnico</dt>
              <dd>{os.tecnico?.nome ?? '—'}</dd>
              <dt>Laudo</dt>
              <dd className="texto">{os.laudo ?? '—'}</dd>
            </dl>
            <div className="tabela">
              <table>
                <caption className="visualmente-oculto">Peças e serviços</caption>
                <thead>
                  <tr>
                    <th scope="col">Descrição</th>
                    <th scope="col" className="num">
                      Qtd.
                    </th>
                    <th scope="col" className="num">
                      Valor unit.
                    </th>
                    <th scope="col" className="num">
                      Subtotal
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {os.itens.map((i, n) => (
                    <tr key={n}>
                      <td>{i.descricao}</td>
                      <td className="num">{i.quantidade}</td>
                      <td className="num">{brl(i.valorUnitario)}</td>
                      <td className="num">{brl(i.subtotal)}</td>
                    </tr>
                  ))}
                  <tr>
                    <td colSpan={3}>Mão de obra</td>
                    <td className="num">{brl(os.maoDeObra)}</td>
                  </tr>
                </tbody>
                <tfoot>
                  <tr>
                    <th scope="row" colSpan={3}>
                      Total
                    </th>
                    <td className="num total">{brl(os.total)}</td>
                  </tr>
                </tfoot>
              </table>
            </div>
          </>
        )}
      </section>

      <footer className="so-imprimir assinaturas">
        <p>Declaro que deixei o aparelho acima para análise/conserto e estou de acordo com o orçamento.</p>
        <div>
          <span>Assinatura do cliente</span>
          <span>Assinatura da loja</span>
        </div>
      </footer>
    </article>
  )
}

/** Dia no fuso do navegador, no formato do input date (AAAA-MM-DD). */
const diaLocal = (d: Date) => d.toLocaleDateString('sv-SE')

function EntregaForm({
  os,
  usuarioId,
  aoSalvar,
  aoCancelar,
}: {
  os: Ordem
  usuarioId: number
  aoSalvar: (corpo: unknown) => Promise<void>
  aoCancelar: () => void
}) {
  const [atendentes, setAtendentes] = useState<Pessoa[]>([])
  const [erroLista, setErroLista] = useState('')
  const [forma, setForma] = useState<FormaPagamento | ''>('')
  const [atendenteId, setAtendenteId] = useState(String(usuarioId))
  const [hoje] = useState(() => diaLocal(new Date()))
  const [dia, setDia] = useState(hoje)
  const [enviando, setEnviando] = useState(false)

  useEffect(() => {
    api<Pessoa[]>('/atendentes').then(setAtendentes, (e) => setErroLista(mensagemDe(e)))
  }, [])

  async function confirmar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    // Hoje: a hora de agora. Outro dia: meio-dia local, para o fuso não empurrar a data para o dia vizinho.
    const data = dia === hoje ? new Date() : new Date(`${dia}T12:00:00`)
    setEnviando(true)
    await aoSalvar({ versao: os.versao, formaPagamento: forma, atendenteId: Number(atendenteId), data: data.toISOString() })
    setEnviando(false)
  }

  return (
    <section className="cartao destaque">
      <h2>Entregar ao cliente</h2>
      <p className="dica">
        Valor a receber: <strong className="num">{brl(os.total)}</strong>
      </p>
      <form className="formulario" onSubmit={confirmar}>
        <fieldset className="largo opcoes">
          <legend>Forma de pagamento</legend>
          {(Object.keys(rotuloPagamento) as FormaPagamento[]).map((f, n) => (
            <label key={f} className="opcao">
              <input
                type="radio"
                name="forma"
                value={f}
                required
                autoFocus={n === 0}
                checked={forma === f}
                onChange={() => setForma(f)}
              />
              {rotuloPagamento[f]}
            </label>
          ))}
        </fieldset>
        <label>
          Atendido por
          <select required value={atendenteId} onChange={(e) => setAtendenteId(e.target.value)}>
            {atendentes.map((a) => (
              <option key={a.id} value={a.id}>
                {a.nome}
              </option>
            ))}
          </select>
          {erroLista && (
            <span className="erro" role="alert">
              Não foi possível carregar os atendentes: {erroLista}
            </span>
          )}
        </label>
        <label>
          Dia da entrega
          <input type="date" required value={dia} min={diaLocal(new Date(os.criadaEm))} max={hoje} onChange={(e) => setDia(e.target.value)} />
        </label>
        <div className="largo rodape-form">
          <span />
          <div className="acoes">
            <button type="button" className="link" onClick={aoCancelar}>
              Voltar sem entregar
            </button>
            <button type="submit" disabled={enviando}>
              {enviando ? 'Registrando…' : 'Confirmar entrega'}
            </button>
          </div>
        </div>
      </form>
    </section>
  )
}

type ItemForm = { descricao: string; quantidade: string; valorUnitario: string }

const centavos = (v: string) => Math.round(Number(v || 0) * 100)

function DiagnosticoForm({
  os,
  aoSalvar,
  aoCancelar,
}: {
  os: Ordem
  aoSalvar: (corpo: unknown) => Promise<void>
  aoCancelar: () => void
}) {
  const [tecnicos, setTecnicos] = useState<Pessoa[]>([])
  const [itens, setItens] = useState<ItemForm[]>(
    os.itens.map((i) => ({ descricao: i.descricao, quantidade: String(i.quantidade), valorUnitario: String(i.valorUnitario) })),
  )
  const [maoDeObra, setMaoDeObra] = useState(String(os.maoDeObra))
  const [enviando, setEnviando] = useState(false)
  const [erroTecnicos, setErroTecnicos] = useState('')
  const adicionar = useRef<HTMLButtonElement>(null)
  // Controlado: a lista de técnicos chega depois e, com defaultValue, o navegador perdia a seleção.
  const [tecnicoId, setTecnicoId] = useState(String(os.tecnico?.id ?? ''))

  useEffect(() => {
    api<Pessoa[]>('/tecnicos').then(setTecnicos, (e) => setErroTecnicos(mensagemDe(e)))
  }, [])

  // Prévia em centavos (sem erro de ponto flutuante); o total oficial vem da API.
  const previa =
    (itens.reduce((s, i) => s + Number(i.quantidade || 0) * centavos(i.valorUnitario), 0) + centavos(maoDeObra)) / 100

  const mudarItem = (n: number, campo: keyof ItemForm, valor: string) =>
    setItens((atual) => atual.map((i, k) => (k === n ? { ...i, [campo]: valor } : i)))

  async function salvar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const f = new FormData(e.currentTarget)
    setEnviando(true)
    await aoSalvar({
      versao: os.versao,
      laudo: String(f.get('laudo') ?? '').trim() || null,
      tecnicoId: tecnicoId ? Number(tecnicoId) : null,
      maoDeObra: Number(maoDeObra || 0),
      itens: itens.map((i) => ({
        descricao: i.descricao.trim(),
        quantidade: Number(i.quantidade),
        valorUnitario: Number(i.valorUnitario),
      })),
    })
    setEnviando(false)
  }

  return (
    <form className="formulario" onSubmit={salvar}>
      <label>
        Técnico responsável
        <select autoFocus value={tecnicoId} onChange={(e) => setTecnicoId(e.target.value)}>
          <option value="">— Nenhum —</option>
          {tecnicos.map((t) => (
            <option key={t.id} value={t.id}>
              {t.nome}
            </option>
          ))}
          {/* Técnico já desativado continua aparecendo na OS antiga. */}
          {os.tecnico && !tecnicos.some((t) => t.id === os.tecnico!.id) && (
            <option value={os.tecnico.id}>{os.tecnico.nome}</option>
          )}
        </select>
        {erroTecnicos && (
          <span className="erro" role="alert">
            Não foi possível carregar os técnicos: {erroTecnicos}
          </span>
        )}
      </label>
      <label className="largo">
        Laudo técnico
        <textarea name="laudo" maxLength={4000} rows={3} defaultValue={os.laudo ?? ''} />
      </label>

      <fieldset className="largo">
        <legend>Peças</legend>
        {itens.map((item, n) => (
          <div className="item" key={n}>
            <label>
              Descrição
              <input required maxLength={200} value={item.descricao} onChange={(e) => mudarItem(n, 'descricao', e.target.value)} />
            </label>
            <label>
              Qtd.
              <input
                required
                type="number"
                min={1}
                max={9999}
                step={1}
                value={item.quantidade}
                onChange={(e) => mudarItem(n, 'quantidade', e.target.value)}
              />
            </label>
            <label>
              Valor unit. (R$)
              <input
                required
                type="number"
                min={0}
                step={0.01}
                value={item.valorUnitario}
                onChange={(e) => mudarItem(n, 'valorUnitario', e.target.value)}
              />
            </label>
            <button
              type="button"
              className="link perigo"
              aria-label={`Remover ${item.descricao || 'peça'}`}
              onClick={() => {
                setItens((atual) => atual.filter((_, k) => k !== n))
                adicionar.current?.focus() // o botão Remover some; sem isto o foco cai no body
              }}
            >
              Remover
            </button>
          </div>
        ))}
        <button
          ref={adicionar}
          type="button"
          className="secundario"
          onClick={() => setItens((atual) => [...atual, { descricao: '', quantidade: '1', valorUnitario: '' }])}
        >
          Adicionar peça
        </button>
      </fieldset>

      <label>
        Mão de obra (R$)
        <input type="number" min={0} step={0.01} required value={maoDeObra} onChange={(e) => setMaoDeObra(e.target.value)} />
      </label>
      <div className="largo rodape-form">
        <p className="total" aria-live="polite" aria-atomic="true">
          Total: <span className="num">{brl(previa)}</span>
        </p>
        <div className="acoes">
          <button type="button" className="link" onClick={aoCancelar}>
            Voltar sem salvar
          </button>
          <button type="submit" disabled={enviando}>
            {enviando ? 'Salvando…' : 'Salvar diagnóstico'}
          </button>
        </div>
      </div>
    </form>
  )
}

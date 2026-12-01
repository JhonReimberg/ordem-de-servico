import { useState } from 'react'
import { Link, useNavigate } from 'react-router'
import Janela from '../Janela'
import { api, brl, dataHora, numeroOs, useBusca } from '../lib/api'
import { temPapel, useSessao, useTitulo } from '../lib/auth'
import { rotuloStatus, type Ordem, type OrdemResumo, type StatusOs } from '../lib/types'
import DadosOrdemForm from './DadosOrdemForm'

const FILTROS = ['', ...Object.keys(rotuloStatus)] as (StatusOs | '')[]

export default function Ordens() {
  const { usuario } = useSessao()
  const [status, setStatus] = useState<StatusOs | ''>('')
  const [busca, setBusca] = useState('')
  const [pagina, setPagina] = useState(1)
  const params = new URLSearchParams({ pagina: String(pagina) })
  if (status) params.set('status', status)
  if (busca.trim()) params.set('busca', busca.trim())
  const { dados: ordens, erro } = useBusca<OrdemResumo[]>(`/ordens?${params}`, [])
  useTitulo('Ordens de serviço')
  const podeAbrir = temPapel(usuario, 'Atendente')
  const filtrando = Boolean(status || busca.trim())
  const [novaOs, setNovaOs] = useState(false)
  const navigate = useNavigate()

  return (
    <section>
      <div className="titulo">
        <h1>Ordens de serviço</h1>
        {podeAbrir && (
          <button type="button" onClick={() => setNovaOs(true)}>
            Nova OS
          </button>
        )}
      </div>

      <div className="filtros">
        <label>
          Buscar
          <input
            type="search"
            placeholder="Nº, cliente, marca ou modelo"
            value={busca}
            onChange={(e) => {
              setBusca(e.target.value)
              setPagina(1)
            }}
          />
        </label>
        <div className="segmentos" role="group" aria-label="Filtrar por status">
          {FILTROS.map((s) => (
            <button
              key={s || 'todas'}
              type="button"
              aria-pressed={status === s}
              onClick={() => {
                setStatus(s)
                setPagina(1)
              }}
            >
              {s ? rotuloStatus[s] : 'Todas'}
            </button>
          ))}
        </div>
      </div>

      {erro && <p className="erro" role="alert">{erro}</p>}

      {novaOs && (
        <Janela titulo="Nova ordem de serviço" aoFechar={() => setNovaOs(false)}>
          <DadosOrdemForm
            rotulo="Abrir OS"
            aoCancelar={() => setNovaOs(false)}
            aoSalvar={async (dados) => {
              const os = await api<Ordem>('/ordens', 'POST', dados)
              navigate(`/ordens/${os.id}`)
            }}
          />
        </Janela>
      )}

      <div className="tabela">
        <table className="linhas-clicaveis">
          <thead>
            <tr>
              <th scope="col">Nº</th>
              <th scope="col">Cliente</th>
              <th scope="col">Aparelho</th>
              <th scope="col">Status</th>
              <th scope="col" className="num">
                Total
              </th>
              <th scope="col">Aberta em</th>
            </tr>
          </thead>
          <tbody>
            {ordens.map((o) => (
              <tr key={o.id}>
                <td className="codigo">
                  <Link to={`/ordens/${o.id}`}>{numeroOs(o.numero)}</Link>
                </td>
                <td>{o.cliente}</td>
                <td>{o.aparelho}</td>
                <td>
                  <span className={`status status-${o.status}`}>{rotuloStatus[o.status]}</span>
                </td>
                <td className="num">{brl(o.total)}</td>
                <td>{dataHora(o.criadaEm)}</td>
              </tr>
            ))}
            {ordens.length === 0 && (
              <tr>
                <td colSpan={6} className="vazio">
                  <p>{filtrando ? 'Nenhuma OS com esses filtros.' : 'Nenhuma ordem de serviço ainda.'}</p>
                  {!filtrando && podeAbrir && (
                    <button type="button" onClick={() => setNovaOs(true)}>
                      Abrir a primeira OS
                    </button>
                  )}
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
      <p className="visualmente-oculto" role="status">
        {ordens.length} ordens nesta página
      </p>

      <Paginacao pagina={pagina} temMais={ordens.length === 20} mudar={setPagina} />
    </section>
  )
}

export function Paginacao({ pagina, temMais, mudar }: { pagina: number; temMais: boolean; mudar: (p: number) => void }) {
  // Tudo coube numa página: os botões só atrapalham.
  if (pagina === 1 && !temMais) return null
  return (
    <nav className="paginacao" aria-label="Paginação">
      <button type="button" disabled={pagina === 1} onClick={() => mudar(pagina - 1)}>
        Anterior
      </button>
      <span>Página {pagina}</span>
      <button type="button" disabled={!temMais} onClick={() => mudar(pagina + 1)}>
        Próxima
      </button>
    </nav>
  )
}

import { useState } from 'react'
import Janela from '../Janela'
import { api, documentoFormatado, mensagemDe, useBusca } from '../lib/api'
import { temPapel, useSessao, useTitulo } from '../lib/auth'
import type { Cliente } from '../lib/types'
import ClienteForm from './ClienteForm'
import { Paginacao } from './Ordens'

export default function Clientes() {
  const { usuario } = useSessao()
  const podeEditar = temPapel(usuario, 'Atendente')
  const [busca, setBusca] = useState('')
  const [pagina, setPagina] = useState(1)
  // null = janela fechada; 'novo' = cadastro; Cliente = edição. Ao fechar, o <dialog> devolve o foco ao botão que abriu.
  const [editando, setEditando] = useState<Cliente | 'novo' | null>(null)
  const [erro, setErro] = useState('')
  useTitulo('Clientes')

  const params = new URLSearchParams({ pagina: String(pagina) })
  if (busca.trim()) params.set('busca', busca.trim())
  const { dados: clientes, erro: erroLista, recarregar } = useBusca<Cliente[]>(`/clientes?${params}`, [])

  async function excluir(c: Cliente) {
    if (!window.confirm(`Excluir ${c.nome}?`)) return
    setErro('')
    try {
      await api(`/clientes/${c.id}`, 'DELETE')
      recarregar()
    } catch (err) {
      setErro(mensagemDe(err))
    }
  }

  return (
    <section>
      <div className="titulo">
        <h1>Clientes</h1>
        {podeEditar && (
          <button type="button" onClick={() => setEditando('novo')}>
            Novo cliente
          </button>
        )}
      </div>

      {(erro || erroLista) && (
        <p className="erro" role="alert">
          {erro || erroLista}
        </p>
      )}

      {editando && (
        <Janela titulo={editando === 'novo' ? 'Novo cliente' : 'Editar cliente'} aoFechar={() => setEditando(null)}>
          <ClienteForm
            inicial={editando === 'novo' ? undefined : editando}
            aoCancelar={() => setEditando(null)}
            aoSalvo={() => {
              setEditando(null)
              recarregar()
            }}
          />
        </Janela>
      )}

      <div className="filtros">
        <label>
          Buscar
          <input
            type="search"
            placeholder="Nome, telefone ou documento"
            value={busca}
            onChange={(e) => {
              setBusca(e.target.value)
              setPagina(1)
            }}
          />
        </label>
      </div>

      <div className="tabela">
        <table>
          <thead>
            <tr>
              <th scope="col">Nome</th>
              <th scope="col">Telefone</th>
              <th scope="col">CPF/CNPJ</th>
              <th scope="col">Cidade</th>
              {podeEditar && <th scope="col">Ações</th>}
            </tr>
          </thead>
          <tbody>
            {clientes.map((c) => (
              <tr key={c.id}>
                <td>
                  {c.nome}
                  {c.email && <small className="sub">{c.email}</small>}
                </td>
                <td>{c.telefone}</td>
                <td className="codigo">{c.documento ? documentoFormatado(c.documento) : '—'}</td>
                <td>{c.cidade ? `${c.cidade}${c.uf ? `/${c.uf}` : ''}` : '—'}</td>
                {podeEditar && (
                  <td className="acoes">
                    <button type="button" className="link" onClick={() => setEditando(c)}>
                      Editar<span className="visualmente-oculto"> {c.nome}</span>
                    </button>
                    {usuario.papel === 'Admin' && (
                      <button type="button" className="link perigo" onClick={() => excluir(c)}>
                        Excluir<span className="visualmente-oculto"> {c.nome}</span>
                      </button>
                    )}
                  </td>
                )}
              </tr>
            ))}
            {clientes.length === 0 && (
              <tr>
                <td colSpan={podeEditar ? 5 : 4} className="vazio">
                  {busca.trim() ? 'Nenhum cliente com essa busca.' : 'Nenhum cliente cadastrado ainda.'}
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
      <p className="visualmente-oculto" role="status">
        {clientes.length} clientes nesta página
      </p>

      <Paginacao pagina={pagina} temMais={clientes.length === 20} mudar={setPagina} />
    </section>
  )
}

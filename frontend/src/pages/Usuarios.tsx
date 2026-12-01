import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { api, mensagemDe } from '../lib/api'
import { useFocoAoFechar, useTitulo } from '../lib/auth'
import { rotuloPapel, type Papel, type Usuario } from '../lib/types'

const PAPEIS = Object.keys(rotuloPapel) as Papel[]

export default function Usuarios() {
  const [usuarios, setUsuarios] = useState<Usuario[]>([])
  // null = formulário fechado; objeto sem id = novo usuário.
  const [editando, setEditando] = useState<Partial<Usuario> | null>(null)
  const [erro, setErro] = useState('')
  const [enviando, setEnviando] = useState(false)
  useTitulo('Usuários')
  const h1 = useFocoAoFechar(!!editando)

  const carregar = useCallback(() => {
    api<Usuario[]>('/usuarios').then(setUsuarios, (e) => setErro(mensagemDe(e)))
  }, [])
  useEffect(carregar, [carregar])

  async function salvar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const f = new FormData(e.currentTarget)
    const senha = String(f.get('senha') ?? '')
    const nome = String(f.get('nome')).trim()
    const papel = f.get('papel') as Papel
    setErro('')
    setEnviando(true)
    try {
      if (editando?.id)
        await api(`/usuarios/${editando.id}`, 'PUT', { nome, papel, ativo: f.get('ativo') === 'on', senha: senha || null })
      else await api('/usuarios', 'POST', { nome, email: String(f.get('email')).trim(), senha, papel })
      setEditando(null)
      carregar()
    } catch (err) {
      setErro(mensagemDe(err))
    } finally {
      setEnviando(false)
    }
  }

  return (
    <section>
      <div className="titulo">
        <h1 ref={h1} tabIndex={-1}>
          Usuários
        </h1>
        {!editando && (
          <button type="button" onClick={() => setEditando({ papel: 'Atendente', ativo: true })}>
            Novo usuário
          </button>
        )}
      </div>

      {erro && <p className="erro" role="alert">{erro}</p>}

      {editando && (
        <form className="formulario cartao" onSubmit={salvar} key={editando.id ?? 'novo'}>
          <h2 className="largo">{editando.id ? `Editar ${editando.email}` : 'Novo usuário'}</h2>
          <label>
            Nome
            <input name="nome" required maxLength={100} defaultValue={editando.nome} autoFocus />
          </label>
          {!editando.id && (
            <label>
              E-mail
              <input name="email" type="email" required maxLength={200} />
            </label>
          )}
          <label>
            Papel
            <select name="papel" defaultValue={editando.papel}>
              {PAPEIS.map((p) => (
                <option key={p} value={p}>
                  {rotuloPapel[p]}
                </option>
              ))}
            </select>
          </label>
          <label>
            {editando.id ? 'Nova senha (deixe vazio para manter)' : 'Senha'}
            <input name="senha" type="password" autoComplete="new-password" minLength={8} maxLength={200} required={!editando.id} />
          </label>
          {editando.id && (
            <label className="caixa">
              <input name="ativo" type="checkbox" defaultChecked={editando.ativo} />
              Ativo (desmarcar derruba a sessão na hora)
            </label>
          )}
          <div className="acoes largo">
            <button type="submit" disabled={enviando}>
              {enviando ? 'Salvando…' : 'Salvar'}
            </button>
            <button type="button" className="link" onClick={() => setEditando(null)}>
              Cancelar
            </button>
          </div>
        </form>
      )}

      <div className="tabela">
        <table>
          <thead>
            <tr>
              <th scope="col">Nome</th>
              <th scope="col">E-mail</th>
              <th scope="col">Papel</th>
              <th scope="col">Situação</th>
              <th scope="col">Ações</th>
            </tr>
          </thead>
          <tbody>
            {usuarios.map((u) => (
              <tr key={u.id}>
                <td>{u.nome}</td>
                <td>{u.email}</td>
                <td>{rotuloPapel[u.papel]}</td>
                <td>{u.ativo ? 'Ativo' : 'Inativo'}</td>
                <td>
                  <button type="button" className="link" onClick={() => setEditando(u)}>
                    Editar<span className="visualmente-oculto"> {u.nome}</span>
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  )
}

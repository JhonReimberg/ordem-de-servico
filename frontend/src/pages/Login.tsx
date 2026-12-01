import { useState, type FormEvent } from 'react'
import { api, mensagemDe } from '../lib/api'
import { useTitulo } from '../lib/auth'
import Marca from '../Marca'
import TrocarTema from '../Tema'
import type { Usuario } from '../lib/types'

export default function Login({ aoEntrar }: { aoEntrar: (u: Usuario) => void }) {
  const [erro, setErro] = useState('')
  const [enviando, setEnviando] = useState(false)
  useTitulo('Entrar')
  const invalido = erro ? { 'aria-invalid': true, 'aria-describedby': 'erro-login' } : {}

  async function entrar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const form = new FormData(e.currentTarget)
    setEnviando(true)
    setErro('')
    try {
      aoEntrar(await api<Usuario>('/auth/login', 'POST', { email: form.get('email'), senha: form.get('senha') }))
    } catch (err) {
      setErro(mensagemDe(err))
      setEnviando(false)
    }
  }

  return (
    <main className="login">
      <TrocarTema />
      <form onSubmit={entrar}>
        <div className="marca">
          <Marca />
        </div>
        <h1>Entrar</h1>
        <label>
          E-mail
          <input name="email" type="email" autoComplete="username" required autoFocus {...invalido} />
        </label>
        <label>
          Senha
          <input name="senha" type="password" autoComplete="current-password" required {...invalido} />
        </label>
        {erro && (
          <p id="erro-login" className="erro" role="alert">
            {erro}
          </p>
        )}
        <button type="submit" disabled={enviando}>
          {enviando ? 'Entrando…' : 'Entrar'}
        </button>
      </form>
    </main>
  )
}

import { StrictMode, useEffect, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter, Link, Navigate, NavLink, Route, Routes, useLocation } from 'react-router'
import { api, ApiError, mensagemDe, quandoPerderSessao } from './lib/api'
import { SessaoContext } from './lib/auth'
import { rotuloPapel, type Usuario } from './lib/types'
import Marca from './Marca'
import TrocarTema from './Tema'
import Clientes from './pages/Clientes'
import Login from './pages/Login'
import OrdemDetalhe from './pages/OrdemDetalhe'
import Ordens from './pages/Ordens'
import Usuarios from './pages/Usuarios'
import './index.css'

// Arquivo de entrada: não exporta nada, então o aviso de fast refresh não se aplica.
// oxlint-disable-next-line react/only-export-components
function App() {
  // undefined = ainda verificando o cookie; null = deslogado.
  const [usuario, setUsuario] = useState<Usuario | null>()
  const [falha, setFalha] = useState('')
  const { pathname } = useLocation()

  useEffect(() => {
    quandoPerderSessao(() => setUsuario(null))
    // Só 401 é "deslogado"; servidor fora do ar não pode parecer que a sessão caiu.
    api<Usuario>('/auth/me').then(setUsuario, (e) =>
      e instanceof ApiError && e.status === 401 ? setUsuario(null) : setFalha(mensagemDe(e)),
    )
  }, [])

  if (falha)
    return (
      <main className="centro">
        <p role="alert">{falha}</p>
        <button type="button" onClick={() => window.location.reload()}>
          Tentar de novo
        </button>
      </main>
    )
  if (usuario === undefined) return <p className="centro">Carregando…</p>
  if (usuario === null) return <Login aoEntrar={setUsuario} />

  const sair = () => {
    // Num computador do balcão, "saí" precisa ser verdade: se o servidor não confirmar, avisa.
    api('/auth/logout', 'POST').then(
      () => setUsuario(null),
      (e) => window.alert(`Não foi possível sair: ${mensagemDe(e)}`),
    )
  }

  return (
    <SessaoContext value={{ usuario, sair }}>
      <a className="pular" href="#conteudo">
        Pular para o conteúdo
      </a>
      <header className="topo nao-imprimir">
        <Link to="/" className="marca">
          <Marca />
        </Link>
        <nav aria-label="Principal">
          {/* Ordens fica ativo também dentro de uma OS (/ordens/:id). */}
          <NavLink to="/" className={() => (pathname === '/' || pathname.startsWith('/ordens') ? 'active' : '')}>
            Ordens
          </NavLink>
          <NavLink to="/clientes">Clientes</NavLink>
          {usuario.papel === 'Admin' && <NavLink to="/usuarios">Usuários</NavLink>}
        </nav>
        <span className="quem">
          <TrocarTema />
          <span>
            {usuario.nome}
            <small>{rotuloPapel[usuario.papel]}</small>
          </span>
          <button type="button" className="link" onClick={sair}>
            Sair
          </button>
        </span>
      </header>
      <main id="conteudo">
        <Routes>
          <Route path="/" element={<Ordens />} />
          <Route path="/ordens/:id" element={<OrdemDetalhe />} />
          <Route path="/clientes" element={<Clientes />} />
          {usuario.papel === 'Admin' && <Route path="/usuarios" element={<Usuarios />} />}
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </main>
    </SessaoContext>
  )
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <BrowserRouter>
      <App />
    </BrowserRouter>
  </StrictMode>,
)

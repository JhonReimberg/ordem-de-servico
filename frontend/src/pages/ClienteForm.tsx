import { useRef, useState, type FormEvent } from 'react'
import { api, digitos, formatarCep, formatarDocumento, mensagemDe, type TipoDocumento } from '../lib/api'
import type { Cliente } from '../lib/types'

type Endereco = { logradouro: string; bairro: string; cidade: string; uf: string }

/** Cadastro e edição de cliente (dentro de uma Janela). O endereço vem do CEP pelo ViaCEP. */
export default function ClienteForm({
  inicial,
  aoSalvo,
  aoCancelar,
}: {
  inicial?: Cliente
  aoSalvo: (cliente: Cliente) => void
  aoCancelar: () => void
}) {
  const [tipo, setTipo] = useState<TipoDocumento>(inicial?.documento?.length === 14 ? 'cnpj' : 'cpf')
  const [documento, setDocumento] = useState(inicial?.documento ? formatarDocumento(inicial.documento, tipo) : '')
  const [cep, setCep] = useState(inicial?.cep ? formatarCep(inicial.cep) : '')
  const [endereco, setEndereco] = useState<Endereco>({
    logradouro: inicial?.logradouro ?? '',
    bairro: inicial?.bairro ?? '',
    cidade: inicial?.cidade ?? '',
    uf: inicial?.uf ?? '',
  })
  const [avisoCep, setAvisoCep] = useState('')
  const [buscandoCep, setBuscandoCep] = useState(false)
  const [erro, setErro] = useState('')
  const [enviando, setEnviando] = useState(false)
  const numero = useRef<HTMLInputElement>(null)

  function trocarTipo(novo: TipoDocumento) {
    setTipo(novo)
    setDocumento((atual) => formatarDocumento(atual, novo))
  }

  async function buscarCep(valor: string) {
    setBuscandoCep(true)
    setAvisoCep('')
    try {
      const res = await fetch(`https://viacep.com.br/ws/${digitos(valor)}/json/`)
      const dados: { erro?: unknown; logradouro?: string; bairro?: string; localidade?: string; uf?: string } = await res.json()
      if (!res.ok || dados.erro) {
        setAvisoCep('CEP não encontrado. Preencha o endereço à mão.')
        return
      }
      setEndereco({
        logradouro: dados.logradouro ?? '',
        bairro: dados.bairro ?? '',
        cidade: dados.localidade ?? '',
        uf: dados.uf ?? '',
      })
      numero.current?.focus() // o resto veio do CEP; falta só o número
    } catch {
      setAvisoCep('Não foi possível consultar o CEP agora. Preencha o endereço à mão.')
    } finally {
      setBuscandoCep(false)
    }
  }

  async function salvar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault()
    const f = new FormData(e.currentTarget)
    const texto = (nome: string) => String(f.get(nome) ?? '').trim() || null
    const corpo = {
      nome: texto('nome'),
      telefone: texto('telefone'),
      email: texto('email'),
      documento: digitos(documento) || null,
      cep: digitos(cep) || null,
      logradouro: endereco.logradouro.trim() || null,
      numero: texto('numero'),
      complemento: texto('complemento'),
      bairro: endereco.bairro.trim() || null,
      cidade: endereco.cidade.trim() || null,
      uf: endereco.uf.trim() || null,
    }
    setErro('')
    setEnviando(true)
    try {
      aoSalvo(
        inicial
          ? await api<Cliente>(`/clientes/${inicial.id}`, 'PUT', corpo)
          : await api<Cliente>('/clientes', 'POST', corpo),
      )
    } catch (err) {
      setErro(mensagemDe(err))
      setEnviando(false)
    }
  }

  const campoEndereco = (campo: keyof Endereco) => ({
    value: endereco[campo],
    onChange: (e: { target: { value: string } }) => setEndereco((atual) => ({ ...atual, [campo]: e.target.value })),
  })

  return (
    <form className="formulario" onSubmit={salvar}>
      <label className="largo">
        Nome
        <input name="nome" required maxLength={150} defaultValue={inicial?.nome} autoFocus />
      </label>
      <label>
        Telefone
        <input name="telefone" type="tel" required maxLength={30} defaultValue={inicial?.telefone} />
      </label>
      <label>
        E-mail (opcional)
        <input name="email" type="email" maxLength={200} defaultValue={inicial?.email ?? ''} />
      </label>

      <div className="documento largo">
        <div className="segmentos" role="group" aria-label="Tipo de documento">
          {(['cpf', 'cnpj'] as const).map((t) => (
            <button key={t} type="button" aria-pressed={tipo === t} onClick={() => trocarTipo(t)}>
              {t.toUpperCase()}
            </button>
          ))}
        </div>
        <label>
          {tipo === 'cpf' ? 'CPF' : 'CNPJ'} (opcional)
          <input
            inputMode="numeric"
            value={documento}
            placeholder={tipo === 'cpf' ? '000.000.000-00' : '00.000.000/0000-00'}
            onChange={(e) => setDocumento(formatarDocumento(e.target.value, tipo))}
          />
        </label>
      </div>

      <fieldset>
        <legend>Endereço (opcional)</legend>
        <label>
          CEP
          <input
            inputMode="numeric"
            value={cep}
            placeholder="00000-000"
            aria-describedby="aviso-cep"
            onChange={(e) => {
              const novo = formatarCep(e.target.value)
              setCep(novo)
              if (digitos(novo).length === 8) void buscarCep(novo)
            }}
          />
          <span id="aviso-cep" className={avisoCep ? 'erro' : 'dica'} role={avisoCep ? 'alert' : undefined}>
            {buscandoCep ? 'Buscando endereço…' : avisoCep || 'Digite o CEP e o endereço se preenche sozinho.'}
          </span>
        </label>
        <label className="largo">
          Rua
          <input maxLength={150} {...campoEndereco('logradouro')} />
        </label>
        <label>
          Número
          <input ref={numero} name="numero" maxLength={20} defaultValue={inicial?.numero ?? ''} />
        </label>
        <label>
          Complemento
          <input name="complemento" maxLength={60} defaultValue={inicial?.complemento ?? ''} />
        </label>
        <label>
          Bairro
          <input maxLength={80} {...campoEndereco('bairro')} />
        </label>
        <label>
          Cidade
          <input maxLength={80} {...campoEndereco('cidade')} />
        </label>
        <label>
          UF
          <input maxLength={2} {...campoEndereco('uf')} />
        </label>
      </fieldset>

      {erro && (
        <p className="erro largo" role="alert">
          {erro}
        </p>
      )}
      <div className="largo rodape-form">
        <span />
        <div className="acoes">
          <button type="button" className="link" onClick={aoCancelar}>
            Cancelar
          </button>
          <button type="submit" disabled={enviando}>
            {enviando ? 'Salvando…' : inicial ? 'Salvar alterações' : 'Cadastrar cliente'}
          </button>
        </div>
      </div>
    </form>
  )
}

// Espelho dos DTOs da API (backend/OrdemServico.Api/Endpoints).

export type Papel = 'Admin' | 'Atendente' | 'Tecnico'
export type StatusOs = 'Aberta' | 'EmAndamento' | 'Pronta' | 'Entregue' | 'Cancelada'

export const rotuloStatus: Record<StatusOs, string> = {
  Aberta: 'Aberta',
  EmAndamento: 'Em andamento',
  Pronta: 'Pronta',
  Entregue: 'Entregue',
  Cancelada: 'Cancelada',
}

export const rotuloPapel: Record<Papel, string> = { Admin: 'Admin', Atendente: 'Atendente', Tecnico: 'Técnico' }

export type FormaPagamento = 'Dinheiro' | 'Pix' | 'CartaoDebito' | 'CartaoCredito'

export const rotuloPagamento: Record<FormaPagamento, string> = {
  Dinheiro: 'Dinheiro',
  Pix: 'PIX',
  CartaoDebito: 'Cartão de débito',
  CartaoCredito: 'Cartão de crédito',
}

export type Usuario = { id: number; nome: string; email: string; papel: Papel; ativo: boolean }
export type Pessoa = { id: number; nome: string }
export type Cliente = {
  id: number
  nome: string
  telefone: string
  email: string | null
  /** Só dígitos: 11 (CPF) ou 14 (CNPJ). */
  documento: string | null
  cep: string | null
  logradouro: string | null
  numero: string | null
  complemento: string | null
  bairro: string | null
  cidade: string | null
  uf: string | null
}
export type Item = { descricao: string; quantidade: number; valorUnitario: number; subtotal: number }

export type DadosOrdem = {
  clienteId: number
  aparelhoTipo: string
  marca: string
  modelo: string
  numeroSerie: string | null
  defeito: string
}

export type OrdemResumo = {
  id: number
  numero: number
  cliente: string
  aparelho: string
  status: StatusOs
  total: number
  criadaEm: string
}

export type Ordem = Omit<DadosOrdem, 'clienteId'> & {
  id: number
  numero: number
  cliente: Cliente
  laudo: string | null
  tecnico: Pessoa | null
  status: StatusOs
  maoDeObra: number
  itens: Item[]
  total: number
  criadaEm: string
  atualizadaEm: string
  entregueEm: string | null
  formaPagamento: FormaPagamento | null
  entreguePor: Pessoa | null
  versao: number
}

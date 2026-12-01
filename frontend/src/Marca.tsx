/** Nome do app com o ícone (prancheta da OS). Usado no topo e no login. */
export default function Marca() {
  return (
    <>
      <svg width="32" height="32" viewBox="0 0 32 32" aria-hidden="true">
        <rect width="32" height="32" rx="7" fill="var(--primaria)" />
        <path d="M10 8h12v16H10z" fill="none" stroke="var(--primaria-texto)" strokeWidth="2" />
        <path d="M13 13h6M13 17h6M13 21h4" stroke="var(--primaria-texto)" strokeWidth="2" />
      </svg>
      <span>
        Ordem de Serviço
        <small>Assistência técnica</small>
      </span>
    </>
  )
}

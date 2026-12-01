using Microsoft.EntityFrameworkCore;

namespace OrdemServico.Api;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Ordem> Ordens => Set<Ordem>();

    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<Usuario>(b =>
        {
            b.Property(u => u.Nome).HasMaxLength(100);
            b.Property(u => u.Email).HasMaxLength(200);
            b.HasIndex(u => u.Email).IsUnique();
            // O índice único só é case-insensitive se todo e-mail for gravado em minúsculas.
            b.ToTable(t => t.HasCheckConstraint("ck_usuarios_email_minusculo", "email = lower(email)"));
            b.Property(u => u.Papel).HasConversion<string>().HasMaxLength(20);
        });

        m.Entity<Cliente>(b =>
        {
            b.Property(c => c.Nome).HasMaxLength(150);
            b.Property(c => c.Telefone).HasMaxLength(30);
            b.Property(c => c.Email).HasMaxLength(200);
            b.Property(c => c.Documento).HasMaxLength(14);
            b.Property(c => c.Cep).HasMaxLength(8);
            b.Property(c => c.Logradouro).HasMaxLength(150);
            b.Property(c => c.Numero).HasMaxLength(20);
            b.Property(c => c.Complemento).HasMaxLength(60);
            b.Property(c => c.Bairro).HasMaxLength(80);
            b.Property(c => c.Cidade).HasMaxLength(80);
            b.Property(c => c.Uf).HasMaxLength(2);
            b.HasIndex(c => c.Nome);
        });

        m.Entity<Ordem>(b =>
        {
            b.ToTable("ordens", t => t.HasCheckConstraint("ck_ordens_mao_de_obra", "mao_de_obra >= 0"));
            b.Property(o => o.Numero).UseIdentityAlwaysColumn();
            b.HasIndex(o => o.Numero).IsUnique();
            b.Property(o => o.AparelhoTipo).HasMaxLength(30);
            b.Property(o => o.Marca).HasMaxLength(60);
            b.Property(o => o.Modelo).HasMaxLength(80);
            b.Property(o => o.NumeroSerie).HasMaxLength(80);
            b.Property(o => o.Defeito).HasMaxLength(2000);
            b.Property(o => o.Laudo).HasMaxLength(4000);
            b.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
            b.HasIndex(o => o.Status);
            b.Property(o => o.MaoDeObra).HasPrecision(12, 2);
            // snake_case renomearia para "versao"; xmin é a coluna de sistema do Postgres.
            b.Property(o => o.Versao).IsRowVersion().HasColumnName("xmin");
            b.HasOne(o => o.Cliente).WithMany().OnDelete(DeleteBehavior.Restrict);
            b.HasOne(o => o.Tecnico).WithMany().OnDelete(DeleteBehavior.Restrict);
            b.HasOne(o => o.EntreguePor).WithMany().OnDelete(DeleteBehavior.Restrict);
            b.Property(o => o.FormaPagamento).HasConversion<string>().HasMaxLength(20);
            b.HasMany(o => o.Itens).WithOne().HasForeignKey(i => i.OrdemId).OnDelete(DeleteBehavior.Cascade);
            b.Ignore(o => o.Total);
            b.Ignore(o => o.Fechada);
        });

        m.Entity<ItemPeca>(b =>
        {
            b.ToTable("itens_peca", t =>
            {
                t.HasCheckConstraint("ck_itens_peca_quantidade", "quantidade > 0");
                t.HasCheckConstraint("ck_itens_peca_valor", "valor_unitario >= 0");
            });
            b.Property(i => i.Descricao).HasMaxLength(200);
            b.Property(i => i.ValorUnitario).HasPrecision(12, 2);
        });
    }
}

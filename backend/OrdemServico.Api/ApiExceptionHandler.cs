using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace OrdemServico.Api;

/// <summary>Converte erros esperados em ProblemDetails; o resto fica com o 500 padrão (logado, sem detalhe para o cliente).</summary>
public class ApiExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        (int status, string title)? map = exception switch
        {
            DomainException e => (StatusCodes.Status422UnprocessableEntity, e.Message),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict,
                "Esta OS foi alterada por outro usuário. Recarregue a página e tente de novo."),
            // Corridas entre a checagem e a gravação (e-mail duplicado, cliente excluído com OS nova, transação serializável).
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } }
                => (StatusCodes.Status409Conflict, "Já existe um registro com estes dados."),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } }
                => (StatusCodes.Status409Conflict, "O registro está em uso e não pode ser alterado assim."),
            PostgresException { SqlState: PostgresErrorCodes.SerializationFailure }
                or DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure } }
                => (StatusCodes.Status409Conflict, "Outra alteração aconteceu ao mesmo tempo. Tente de novo."),
            _ => null,
        };
        if (map is null) return false;

        http.Response.StatusCode = map.Value.status;
        return await problems.TryWriteAsync(new()
        {
            HttpContext = http,
            Exception = exception,
            ProblemDetails = { Status = map.Value.status, Title = map.Value.title },
        });
    }
}

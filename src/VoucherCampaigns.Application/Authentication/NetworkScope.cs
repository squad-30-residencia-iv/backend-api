namespace VoucherCampaigns.Application.Authentication;

internal static class NetworkScope
{
    /// <summary>
    /// Rede informada por quem chama (filtro, corpo ou a própria rede pelo id): fora do escopo é <c>403</c> (US-02.5).
    /// A resposta não depende de a rede existir, então não revela nada.
    /// </summary>
    public static void Ensure(ICurrentUser currentUser, Guid networkId)
    {
        if (!CanSee(currentUser, networkId))
        {
            throw new ScopeForbiddenException();
        }
    }

    /// <summary>
    /// Rede de um recurso já carregado pelo id (spec GH-095, SEC-14): fora do escopo responde como recurso inexistente,
    /// com a exceção de "não encontrado" do próprio recurso, para não confirmar que o id existe em outra rede.
    /// </summary>
    public static void EnsureVisible(ICurrentUser currentUser, Guid networkId, Func<Exception> notFound)
    {
        if (!CanSee(currentUser, networkId))
        {
            throw notFound();
        }
    }

    private static bool CanSee(ICurrentUser currentUser, Guid networkId) =>
        currentUser.IsPlatformAdmin || networkId == currentUser.NetworkId;
}

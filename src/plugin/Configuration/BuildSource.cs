using MegabonkTogether.Common.Models;

namespace MegabonkTogether.Configuration
{
    internal static class BuildSource
    {
#if THUNDERSTORE
        public const ClientSource Current = ClientSource.Thunderstore;
#elif PROTON
        public const ClientSource Current = ClientSource.GitHubProton;
#elif NEXUS
        public const ClientSource Current = ClientSource.Nexus;
#elif GAMEBANANA
        public const ClientSource Current = ClientSource.GameBanana;
#else
        public const ClientSource Current = ClientSource.GitHub;
#endif
    }
}

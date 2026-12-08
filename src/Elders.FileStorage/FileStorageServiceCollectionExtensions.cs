using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FileStorage
{
    public static class FileStorageServiceCollectionExtensions
    {
        public static IServiceCollection AddFileStorage(this IServiceCollection services)
        {
            services.TryAddSingleton<IFileGenerator, FileGenerator>();

            return services;
        }
    }
}

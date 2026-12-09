using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace FileStorage.Azure
{
    public static class AzureFileStorageServiceCollectionExtensions
    {
        public static IServiceCollection AddAzureStorage(this IServiceCollection services, string configSectionPath = "AzureStorage")
        {
            services.AddFileStorage();
            services.AddOptions<AzureStorageOptions>().BindConfiguration(configSectionPath);
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<AzureStorageOptions>, AzureStorageOptionsValidator>());
            services.TryAddSingleton(provider => new AzureFileStorageRepository(
                provider.GetRequiredService<IOptions<AzureStorageOptions>>().Value,
                provider.GetRequiredService<IFileGenerator>()));
            services.TryAddSingleton<IFileStorageRepository>(provider => provider.GetRequiredService<AzureFileStorageRepository>());

            return services;
        }

        sealed class AzureStorageOptionsValidator : IValidateOptions<AzureStorageOptions>
        {
            public ValidateOptionsResult Validate(string name, AzureStorageOptions options)
            {
                try
                {
                    options.Validate();
                    return ValidateOptionsResult.Success;
                }
                catch (ArgumentException ex)
                {
                    return ValidateOptionsResult.Fail(ex.Message);
                }
            }
        }
    }
}

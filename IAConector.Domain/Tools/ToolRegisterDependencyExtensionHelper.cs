using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace IAConector.Domain.Tools;
public static class ToolRegisterDependencyExtensionHelper {

    public enum EnumTypeRegisterDependency {
        Scoped = 0,
        Transient,
        Singleton,
    }

    public static IServiceCollection AddCustomRegisterDependency(this IServiceCollection services, string assemblyStringName, Func<Type, bool>? filterToImplementClass = null, Func<Type, bool>? filterToInterface = null, EnumTypeRegisterDependency typeRegisterDependency = EnumTypeRegisterDependency.Scoped) {
        try {
            var vTypesToRegister = Assembly.Load(assemblyStringName)
                .GetTypes()
                .Where(filterToImplementClass ?? (_ => true)).ToList();

            foreach(var vImplement in vTypesToRegister) {
                Type? vInterface = Assembly.Load(assemblyStringName)
                                    .GetTypes()
                                    .Where(x => x.Name.Contains(vImplement.Name))
                                    .Where(filterToInterface ?? (_ => true)).FirstOrDefault();

                if(vInterface != null) {
                    switch(typeRegisterDependency) {
                        case EnumTypeRegisterDependency.Scoped:
                            services.AddScoped(vInterface, vImplement);
                            break;
                        case EnumTypeRegisterDependency.Transient:
                            services.AddTransient(vInterface, vImplement);
                            break;
                        case EnumTypeRegisterDependency.Singleton:
                            services.AddSingleton(vInterface, vImplement);
                            break;
                        default:
                            services.AddScoped(vInterface, vImplement);
                            break;
                    }
                }
            }
        } catch(Exception) {
            throw;
        }
        return services;
    }

    public static IServiceCollection AddCustomDefaultRegisterDependency(this IServiceCollection services, string assemblyStringName, EnumTypeRegisterDependency typeRegisterDependency = EnumTypeRegisterDependency.Scoped) {
        try {
            AddCustomRegisterDependency(services, assemblyStringName,
                x => !string.IsNullOrEmpty(x.Namespace) && x.IsClass && (x.Name.EndsWith("AppService") || x.Name.EndsWith("Manager")),
                y => !string.IsNullOrEmpty(y.Namespace) && y.IsInterface && y.Name.StartsWith("I") && (y.Name.EndsWith("AppService") || y.Name.EndsWith("Manager")),
                ToolRegisterDependencyExtensionHelper.EnumTypeRegisterDependency.Scoped
                );

        } catch(Exception) {
            throw;
        }
        return services;
    }
}
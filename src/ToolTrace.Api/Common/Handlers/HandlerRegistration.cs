using System.Reflection;

namespace ToolTrace.Api.Common.Handlers;

public static class HandlerRegistration
{
    /// <summary>
    /// Registers every concrete <see cref="IHandler{TRequest, TResponse}"/> in <paramref name="assembly"/> as a
    /// scoped service under each handler interface it implements. Scoped, because handlers depend on the
    /// scoped <c>DbContext</c>; a singleton handler would capture one request's context forever.
    /// </summary>
    public static IServiceCollection AddHandlersFromAssembly(this IServiceCollection services, Assembly assembly)
    {
        IEnumerable<Type> handlerTypes = assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false });

        foreach (Type handlerType in handlerTypes)
        {
            IEnumerable<Type> handlerInterfaces = handlerType.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IHandler<,>));

            foreach (Type handlerInterface in handlerInterfaces)
            {
                services.AddScoped(handlerInterface, handlerType);
            }
        }

        return services;
    }
}

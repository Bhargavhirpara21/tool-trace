using System.Reflection;

namespace ToolTrace.Api.Common.Handlers;

public static class HandlerRegistration
{
    /// <summary>
    /// Registers every concrete <see cref="IHandler{TRequest, TResponse}"/> in <paramref name="assembly"/> as a
    /// scoped service under each handler interface it implements. Scoped, because handlers depend on the
    /// scoped <c>DbContext</c>; a singleton handler would capture one request's context forever.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Two classes implement the same handler interface. The container would silently resolve whichever was registered
    /// last, so which one an endpoint runs would depend on type-scan order; startup fails instead, naming both.
    /// </exception>
    public static IServiceCollection AddHandlersFromAssembly(this IServiceCollection services, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        IEnumerable<Type> handlerTypes = assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false });

        Dictionary<Type, Type> registered = [];
        foreach (Type handlerType in handlerTypes)
        {
            IEnumerable<Type> handlerInterfaces = handlerType.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IHandler<,>));

            foreach (Type handlerInterface in handlerInterfaces)
            {
                if (!registered.TryAdd(handlerInterface, handlerType))
                {
                    throw new InvalidOperationException(
                        $"Two handlers implement {Describe(handlerInterface)}: {registered[handlerInterface].FullName} and " +
                        $"{handlerType.FullName}. Each request type must have exactly one handler (ADR-002).");
                }

                services.AddScoped(handlerInterface, handlerType);
            }
        }

        return services;
    }

    private static string Describe(Type handlerInterface)
    {
        Type[] arguments = handlerInterface.GetGenericArguments();
        return $"IHandler<{arguments[0].Name}, {arguments[1].Name}>";
    }
}

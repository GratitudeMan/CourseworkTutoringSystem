using Microsoft.Extensions.DependencyInjection;

namespace HomeworkTutor.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // 业务服务注册在 Infrastructure 层实现
        return services;
    }
}

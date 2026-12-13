using Hangfire;
using MediatR;
using Microsoft.Extensions.Logging;
using SoundWave.Identity.Common;
using SoundWave.SharedKernel.Email;

namespace SoundWave.Identity.Events.Notifications.UserRegistered;

/// <summary>
/// Handles sending the welcome email to a newly registered user.
/// </summary>
internal class SendWelcomeEmailHandler : INotificationHandler<UserRegisteredNotification>
{
    private readonly IBackgroundJobClient _backgroundJobClient;
    private readonly ILogger<SendWelcomeEmailHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SendWelcomeEmailHandler"/> class.
    /// </summary>
    /// <param name="backgroundJobClient">The Hangfire background job client.</param>
    /// <param name="logger">The logger instance.</param>
    public SendWelcomeEmailHandler(IBackgroundJobClient backgroundJobClient, ILogger<SendWelcomeEmailHandler> logger)
    {
        _backgroundJobClient = backgroundJobClient;
        _logger = logger;
    }

    /// <summary>
    /// Sends a welcome email to the user after registration using Hangfire background job.
    /// </summary>
    /// <param name="notification">The user registered notification payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the completion of enqueuing the job.</returns>
    public Task Handle(UserRegisteredNotification notification, CancellationToken cancellationToken = default)
    {
        var request = new EmailRequest
        {
            ToName = notification.FullName,
            ToEmail = notification.Email,
            Subject = Constants.Email.Subjects.Welcome,
            Template = EmailTemplates.Welcome.ToString(),
            TemplateModel = new Dictionary<string, string>
            {
                { Constants.Email.TemplateKeys.FullName, notification.FullName },
                { Constants.Email.TemplateKeys.Year, DateTime.Now.Year.ToString() }
            }
        };

        _backgroundJobClient.Enqueue<ISendEmailJob>(job =>
            job.Execute(request, Constants.TEMPLATE_ROOT, default)
        );

        _logger.LogInformation("Welcome email job enqueued for {ToEmail}, userId: {UserId}", notification.Email, notification.UserId);

        return Task.CompletedTask;
    }
}

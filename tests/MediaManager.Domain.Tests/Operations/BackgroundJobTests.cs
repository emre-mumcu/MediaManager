using MediaManager.Domain.Common;
using MediaManager.Domain.Operations;

namespace MediaManager.Domain.Tests.Operations;

public sealed class BackgroundJobTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void New_job_is_queued_with_version_7_id()
    {
        var job = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.High, T0);

        Assert.Equal(JobStatus.Queued, job.Status);
        Assert.Equal(0, job.Attempt);
        Assert.Equal(7, job.Id.Version);
    }

    [Fact]
    public void Happy_path_runs_to_success()
    {
        var job = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.Normal, T0);

        job.Start(T0.AddSeconds(1));
        job.ReportProgress(0.5, "yarı");
        job.Succeed(T0.AddSeconds(2));

        Assert.Equal(JobStatus.Succeeded, job.Status);
        Assert.Equal(1, job.Progress);
        Assert.Equal(1, job.Attempt);
        Assert.Equal(T0.AddSeconds(2), job.CompletedAt);
    }

    [Theory]
    [InlineData(-0.5, 0)]
    [InlineData(1.7, 1)]
    public void Progress_is_clamped(double reported, double expected)
    {
        var job = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.Normal, T0);
        job.Start(T0);

        job.ReportProgress(reported, null);

        Assert.Equal(expected, job.Progress);
    }

    [Fact]
    public void Failed_job_can_be_retried_until_attempts_are_exhausted()
    {
        var job = BackgroundJob.Create(JobKind.ProbeBatch, JobPriority.Normal, T0, maxAttempts: 2);

        job.Start(T0);
        job.Fail("disk okunamadı", T0);
        Assert.True(job.CanRetry);
        job.Retry();
        Assert.Equal(JobStatus.Queued, job.Status);

        job.Start(T0);
        job.Fail("disk okunamadı", T0);
        Assert.False(job.CanRetry);
        Assert.Throws<DomainException>(job.Retry);
        Assert.Equal("disk okunamadı", job.Error);
    }

    [Fact]
    public void Interrupted_job_can_be_restarted_and_clears_previous_error()
    {
        var job = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.Normal, T0);
        job.Start(T0);

        job.MarkInterrupted();
        Assert.Equal(JobStatus.Interrupted, job.Status);

        job.Start(T0.AddMinutes(1));
        Assert.Equal(JobStatus.Running, job.Status);
        Assert.Equal(2, job.Attempt);
    }

    [Theory]
    [InlineData(JobStatus.Queued)]
    [InlineData(JobStatus.Running)]
    [InlineData(JobStatus.Interrupted)]
    public void Cancel_is_allowed_from_active_states(JobStatus from)
    {
        var job = InState(from);

        job.Cancel(T0);

        Assert.Equal(JobStatus.Cancelled, job.Status);
    }

    [Fact]
    public void Invalid_transitions_are_rejected()
    {
        var queued = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.Normal, T0);
        Assert.Throws<DomainException>(() => queued.Succeed(T0));
        Assert.Throws<DomainException>(() => queued.ReportProgress(0.1, null));
        Assert.Throws<DomainException>(queued.MarkInterrupted);

        var succeeded = InState(JobStatus.Running);
        succeeded.Succeed(T0);
        Assert.Throws<DomainException>(() => succeeded.Start(T0));
        Assert.Throws<DomainException>(() => succeeded.Cancel(T0));
    }

    [Fact]
    public void Job_requires_at_least_one_attempt() =>
        Assert.Throws<DomainException>(() => BackgroundJob.Create(JobKind.Backup, JobPriority.Low, T0, maxAttempts: 0));

    private static BackgroundJob InState(JobStatus status)
    {
        var job = BackgroundJob.Create(JobKind.LibraryScan, JobPriority.Normal, T0);
        if (status is JobStatus.Running or JobStatus.Interrupted)
        {
            job.Start(T0);
        }

        if (status == JobStatus.Interrupted)
        {
            job.MarkInterrupted();
        }

        return job;
    }
}

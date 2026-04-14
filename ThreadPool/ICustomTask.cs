namespace ThreadPool
{
    public interface ICustomTask
    {
        Task ExecuteAsync();
        string Name { get; }
    }
}
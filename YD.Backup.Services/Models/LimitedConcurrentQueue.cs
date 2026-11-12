using System.Collections.Concurrent;
using System.Diagnostics;

namespace YD.Backup.Services.Models
{
    public class LimitedConcurrentTaskQueue : ConcurrentDictionary<int, Task>
    {
        private int _size = 0;

        private LimitedConcurrentTaskQueue()
        {
        }

        public LimitedConcurrentTaskQueue(int size) 
        {
            _size = size;
        }

        public void Add(Task task)
        {
            if (Count >= _size)
            {
                var itemsToRemove = (Count - _size) + 1;

                for (int i = 0; i < itemsToRemove; i++)
                {
                    var finishedTask = default(KeyValuePair<int, Task>);

                    while (finishedTask.Key is 0)
                        finishedTask = this.Where(x => x.Value.IsCompleted).FirstOrDefault();

                    TryRemove(finishedTask);
                }
            }

            TryAdd(task.GetHashCode(), task);
        }
    }
}

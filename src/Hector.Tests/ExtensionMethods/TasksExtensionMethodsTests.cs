using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAssertions;

namespace Hector.Tests.ExtensionMethods
{
    public class TasksExtensionMethodsTests
    {
        [Fact]
        public async Task AsResultTask_Value_ReturnsCompletedTaskWithValue()
        {
            Task<int> task = 5.AsResultTask();

            task.IsCompletedSuccessfully.Should().BeTrue();
            (await task).Should().Be(5);
        }

        [Fact]
        public async Task AsResultValueTask_Value_ReturnsValue()
        {
            (await 5.AsResultValueTask()).Should().Be(5);
        }

        [Fact]
        public async Task AsValueTask_Task_ReturnsTaskResult()
        {
            (await Task.FromResult(7).AsValueTask()).Should().Be(7);
        }

        [Fact]
        public async Task WhenAllAsync_Tasks_ReturnsResultsInOrder()
        {
            Task<int>[] tasks = [Task.FromResult(1), Task.FromResult(2), Task.FromResult(3)];

            IEnumerable<int> results = await tasks.WhenAllAsync();

            results.Should().Equal(1, 2, 3);
        }

        [Fact]
        public async Task WhenAllAsync_Null_ReturnsEmpty()
        {
            IEnumerable<Task<int>>? tasks = null;

            IEnumerable<int> results = await tasks!.WhenAllAsync();

            results.Should().BeEmpty();
        }

        [Fact]
        public async Task WhenAllAsync_FaultedTask_ThrowsItsException()
        {
            Task<int>[] tasks = [Task.FromResult(1), Task.FromException<int>(new InvalidOperationException("boom"))];

            Func<Task> act = async () => await tasks.WhenAllAsync();

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
        }
    }
}

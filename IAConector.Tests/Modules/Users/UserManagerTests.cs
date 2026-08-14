using FluentAssertions;
using IAConector.Application.Dtos.Commons;
using IAConector.Application.Exceptions;
using IAConector.Application.Modules.Users;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using Maxxa.Shared.Abstractions.Persistence;
using Moq;

namespace IAConector.Tests.Modules.Users;

public class UserManagerTests {

    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IRepositoryAsync<User>> _repositoryMock = new();
    private readonly UserManager _sut;

    public UserManagerTests() {
        _unitOfWorkMock.Setup(x => x.Repository<User>()).Returns(_repositoryMock.Object);
        _sut = new UserManager(_unitOfWorkMock.Object);
    }

    [Fact]
    public async Task GetByIdAsync_WhenUserExists_ReturnsUser() {
        var expected = new User { Id = 1, Name = "Ana", Email = "ana@test.com" };
        _repositoryMock.Setup(x => x.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(expected);

        var result = await _sut.GetByIdAsync(1);

        result.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task GetByIdAsync_WhenUserNotFound_ThrowsCustomFriendlyException() {
        _repositoryMock.Setup(x => x.GetByIdAsync(99, It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);

        var act = async () => await _sut.GetByIdAsync(99);

        await act.Should().ThrowAsync<CustomFriendlyException>()
            .WithMessage(ToolMessages.InformationToUser.TheRecordNotExist);
    }

    [Fact]
    public async Task ListAsync_ReturnsPaginationWithUsers() {
        var users = new List<User> {
            new() { Id = 1, Name = "Ana", Email = "ana@test.com" },
            new() { Id = 2, Name = "Luis", Email = "luis@test.com" }
        };

        _repositoryMock
            .Setup(x => x.ListAndCountAsync(It.IsAny<Maxxa.Shared.Abstractions.Persistence.Specifications.GenericSpecificationPagined<User>>()))
            .ReturnsAsync((users.AsEnumerable(), 2));

        var query = new PaginationBaseQuery { PageIndex = 1, PageSize = 10 };

        var result = await _sut.ListAsync(query);

        result.Count.Should().Be(2);
        result.PageCount.Should().Be(1);
        result.Data.Should().HaveCount(2);
        result.Data[0].Name.Should().Be("Ana");
    }

    [Fact]
    public async Task DeleteAsync_WhenUserExists_ReturnsTrue() {
        var user = new User { Id = 5, Name = "Borrar", Email = "del@test.com" };
        _repositoryMock.Setup(x => x.GetByIdAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        _repositoryMock.Setup(x => x.DeleteAsync(user, It.IsAny<CancellationToken>())).Returns(Task.FromResult(1));
        _unitOfWorkMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var result = await _sut.DeleteAsync(5);

        result.Should().BeTrue();
        _repositoryMock.Verify(x => x.DeleteAsync(user, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_WhenUserNotFound_ThrowsCustomFriendlyException() {
        _repositoryMock.Setup(x => x.GetByIdAsync(99, It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);

        var act = async () => await _sut.DeleteAsync(99);

        await act.Should().ThrowAsync<CustomFriendlyException>()
            .WithMessage(ToolMessages.InformationToUser.TheRecordNotExist);
    }

    [Fact]
    public async Task CreateAsync_WhenEmailIsUnique_ReturnsCreatedUser() {
        var input = new User { Name = "Nuevo", Email = "nuevo@test.com" };
        _repositoryMock
            .Setup(x => x.CountAsync(It.IsAny<Maxxa.Shared.Abstractions.Persistence.Specifications.GenericSpecification<User>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        _repositoryMock.Setup(x => x.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User u, CancellationToken _) => u);
        _unitOfWorkMock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var result = await _sut.CreateAsync(input);

        result.Name.Should().Be("Nuevo");
        result.Email.Should().Be("nuevo@test.com");
        result.Id.Should().Be(0);
        _repositoryMock.Verify(x => x.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WhenEmailAlreadyExists_ThrowsCustomFriendlyException() {
        var input = new User { Name = "Duplicado", Email = "existente@test.com" };
        _repositoryMock
            .Setup(x => x.CountAsync(It.IsAny<Maxxa.Shared.Abstractions.Persistence.Specifications.GenericSpecification<User>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var act = async () => await _sut.CreateAsync(input);

        await act.Should().ThrowAsync<CustomFriendlyException>()
            .WithMessage(ToolMessages.InformationToUser.TheRecordAlreadyExist);
    }
}

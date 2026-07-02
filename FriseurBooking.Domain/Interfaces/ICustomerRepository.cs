using System.Data;
using FriseurBooking.Domain.Entities;

namespace FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;

public interface ICustomerRepository
{
    Task<Result<Guid>> UpsertCustomerAsync(Customer customer, IDbTransaction transaction, CancellationToken cancellationToken = default);
}
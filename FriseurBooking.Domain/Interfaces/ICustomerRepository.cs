using System.Data;
using System.Data.Common;
using FriseurBooking.Domain.Entities;

namespace FriseurBooking.Domain.Interfaces;
using FriseurBooking.Domain.Results;

public interface ICustomerRepository
{
    Task<Result<Guid>> UpsertCustomerAsync(Customer customer, DbTransaction transaction, CancellationToken cancellationToken = default);
}
using FriseurBooking.Application.Responses;
using FriseurBooking.Domain.Results;
using FriseurBooking.Domain.Results;
using Microsoft.AspNetCore.Mvc;

namespace FriseurBooking.WebApi.Extensions;

public static class ResultExtensions
{
    public static IActionResult ToActionResult(this Result result)
    {
        if (result.IsSuccess)
        {
            return new OkObjectResult(ApiResponse.Success());
        }

        // Tùy biến StatusCode dựa theo mã Code lỗi nếu muốn, mặc định MVP chơi 400
        return new BadRequestObjectResult(ApiResponse.Failure(result.ErrorInfo));
    }

    public static IActionResult ToActionResult<T>(this Result<T> result)
    {
        if (result.IsSuccess)
        {
            return new OkObjectResult(ApiResponse<T>.Success(result.Value!));
        }

        return new BadRequestObjectResult(ApiResponse<T>.Failure(result.ErrorInfo));
    }
}
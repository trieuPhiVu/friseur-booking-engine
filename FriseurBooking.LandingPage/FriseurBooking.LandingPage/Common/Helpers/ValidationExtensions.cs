using FluentValidation;
using Microsoft.AspNetCore.Components.Forms;

namespace FriseurBooking.LandingPage.Common.Helpers;

public static class ValidationExtensions
{
    /// <summary>
    /// Hàm ma thuật giúp ôm trọn bộ luật từ Class Backend sang Class Frontend trùng tên thuộc tính
    /// </summary>
    public static void CopyRulesFrom<T, TProperty, TTarget>(
        this IRuleBuilder<T, TProperty> ruleBuilder, 
        IValidator<TTarget> targetValidator, 
        string targetPropertyName) where TTarget : new() // 👈 Bỏ tham số editContext ở đây
    {
        ruleBuilder.Custom((value, context) =>
        {
            // 1. Tạo instance giả lập của Backend
            var instance = new TTarget();
            
            var prop = typeof(TTarget).GetProperty(targetPropertyName);
            if (prop != null && prop.CanWrite)
            {
                prop.SetValue(instance, value);
            }

            // 2. Ép Backend Validator chạy riêng thuộc tính đó
            var result = targetValidator.Validate(instance, options => options.IncludeProperties(targetPropertyName));

            // 3. Đổ lỗi mới vào (nếu có)
            foreach (var error in result.Errors)
            {
                context.AddFailure(error.ErrorMessage);
            }
        });
    }
}
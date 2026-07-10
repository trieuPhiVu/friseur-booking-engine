using Microsoft.AspNetCore.Components;
using FriseurBooking.Application.Features.Booking.Queries;
using FriseurBooking.Application.Interfaces;
using FriseurBooking.LandingPage.States;

namespace FriseurBooking.LandingPage.Components.Booking
{
    public partial class DateTimePickerStage
    {
        [Inject] protected BookingState State { get; set; } = null!;
        [Inject] protected BookingCoordinator Coordinator { get; set; } = null!;
        protected List<DateTime> DaysInMonth = [];
        protected int EmptySlotsBeforeFirstDay { get; set; }

        #region QUẢN LÝ TẬP TRUNG TAILWIND CLASS

        protected const string raw_theme_color = "[#2D362E]";
        protected const string text_theme = "text-[#2D362E]";
        protected const string text_theme_muted = "text-[#2D362E]/60";
        protected const string text_theme_light = "text-[#2D362E]/40";
        protected const string border_theme_fade = "border-[#2D362E]/5";

        protected readonly string SubmitButtonClass =
            $"w-full px-6 py-3 bg-[#2D362E] hover:bg-[#3d4a3f] text-white font-medium text-xs " +
            $"tracking-widest uppercase rounded-full shadow-lg shadow-[#2D362E]/10 transition-all duration-300 " +
            $"transform active:scale-95 flex items-center justify-center space-x-1 group";

        #endregion

        protected override async Task OnInitializedAsync()
        {
            GenerateCalendar();
            // Nếu chưa có lịch trong kho (lần đầu vào) thì mới chủ động quét API
            if (State.RealTimeSlots.Count == 0 && string.IsNullOrEmpty(State.ErrorMessage))
            {
                await Coordinator.FetchAvailableSlotsAsync();
            }
        }

        protected void GenerateCalendar()
        {
            DaysInMonth.Clear();
            int days = DateTime.DaysInMonth(State.CurrentMonth.Year, State.CurrentMonth.Month);
            for (int i = 1; i <= days; i++)
            {
                DaysInMonth.Add(new DateTime(State.CurrentMonth.Year, State.CurrentMonth.Month, i));
            }

            // Tính toán thứ của ngày đầu tiên trong tháng (Thứ Hai = 1, ..., Chủ Nhật = 7)
            var firstDayOfMonth = new DateTime(State.CurrentMonth.Year, State.CurrentMonth.Month, 1);
            var firstDayOfWeek = firstDayOfMonth.DayOfWeek;
            EmptySlotsBeforeFirstDay = firstDayOfWeek == DayOfWeek.Sunday ? 7 : (int)firstDayOfWeek;
        }

        protected async Task ChangeMonth(int direction)
        {
            State.CurrentMonth = State.CurrentMonth.AddMonths(direction);
            GenerateCalendar();

            if (State.SelectedDate.Month != State.CurrentMonth.Month || State.SelectedDate.Year != State.CurrentMonth.Year)
            {
                State.SelectedTimeSlot = null;
                State.RealTimeSlots.Clear();
            }
            else
            {
                await Coordinator.FetchAvailableSlotsAsync();
            }
        }

        protected async Task SelectDate(DateTime date)
        {
            if (date < DateTime.Today || date.DayOfWeek == DayOfWeek.Sunday) return;
            State.SelectedDate = date;
            State.SelectedTimeSlot = null;
            await Coordinator.FetchAvailableSlotsAsync();
        }

        protected IEnumerable<string> GetSlotsByPeriod(string period)
        {
            return period switch
            {
                "Vormittag" => State.RealTimeSlots.Where(s => int.TryParse(s.Split(':')[0], out var h) && h < 12),
                "Nachmittag" => State.RealTimeSlots.Where(s => int.TryParse(s.Split(':')[0], out var h) && h >= 12 && h < 17),
                "Abend" => State.RealTimeSlots.Where(s => int.TryParse(s.Split(':')[0], out var h) && h >= 17),
                _ => []
            };
        }

        protected void SelectedTimeSlot(string slot)
        {
            State.SelectedTimeSlot = slot;
            State.NotifyStateChanged();
        }
        protected async Task ProceedToStep3()
        {
            if (string.IsNullOrEmpty(State.SelectedTimeSlot)) return;

            var timeParts = State.SelectedTimeSlot.Split(':');
            int hours = int.Parse(timeParts[0]);
            int minutes = int.Parse(timeParts[1]);

            var localDateTime = new DateTime(State.SelectedDate.Year, State.SelectedDate.Month, State.SelectedDate.Day, hours, minutes, 0,
                DateTimeKind.Unspecified);
            TimeZoneInfo berlinZone = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
            DateTimeOffset finalBookingTime = new DateTimeOffset(localDateTime, berlinZone.GetUtcOffset(localDateTime));

            // Báo cho nhạc trưởng chốt hạ để nhảy sang bước 3
            Coordinator.SelectDateTime(finalBookingTime, State.SelectedTimeSlot);
        }

        protected void HandleBack()
        {
            Coordinator.MoveBack();
        }
    }
}
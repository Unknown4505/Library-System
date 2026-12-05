using System.Globalization;

namespace BookKiosk.CMS.Helpers
{
    public static class MoneyHelper
    {
        private static readonly CultureInfo VnCulture = new CultureInfo("vi-VN");

        public static string Number(decimal amount) => amount.ToString("#,0.############################", VnCulture);

        public static string FormatVnd(decimal? amount)
        {
            if (!amount.HasValue) return "0 đ";
            return Number(amount.Value) + " đ";
        }

        public static string FormatVnd(decimal amount)
        {
            return Number(amount) + " đ";
        }
    }
}

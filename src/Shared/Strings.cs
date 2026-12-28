using System;
using System.Globalization;

namespace StudyLock.Shared
{
    public static class UiLanguages
    {
        public const string Auto = "auto";
        public const string ZhTw = "zh-TW";
        public const string En = "en";
    }

    public static class Strings
    {
        public static bool ResolveIsChinese(string uiLanguage)
        {
            if (string.Equals(uiLanguage, UiLanguages.ZhTw, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(uiLanguage, "zh", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (string.Equals(uiLanguage, UiLanguages.En, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string culture = CultureInfo.CurrentUICulture != null ? CultureInfo.CurrentUICulture.Name : "";
            return culture.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        }

        public static string T(bool zh, string zhText, string enText)
        {
            return zh ? zhText : enText;
        }

        public static string DefaultEmergencyPhrase(bool zh)
        {
            return zh
                ? "我確認目前有緊急事務必須提前解鎖主帳戶並願意放棄今次溫書目標"
                : "I confirm there is an urgent matter requiring me to unlock my main account early and forfeit this study goal";
        }

        public static string ResolveEmergencyPhrase(AppConfig config, bool zh)
        {
            if (config != null && !string.IsNullOrWhiteSpace(config.EmergencyConfirmPhrase))
            {
                return config.EmergencyConfirmPhrase.Trim();
            }
            return DefaultEmergencyPhrase(zh);
        }

        public static string FormatDuration(int totalSeconds, bool zh)
        {
            if (totalSeconds < 0) totalSeconds = 0;
            int h = totalSeconds / 3600;
            int m = (totalSeconds % 3600) / 60;
            if (zh)
            {
                if (h > 0 && m > 0) return string.Format("{0} 小時 {1} 分鐘", h, m);
                if (h > 0) return string.Format("{0} 小時", h);
                return string.Format("{0} 分鐘", m);
            }
            if (h > 0 && m > 0) return string.Format("{0}h {1}m", h, m);
            if (h > 0) return string.Format("{0}h", h);
            return string.Format("{0}m", m);
        }

        public static string FormatClockMode(string clockMode, int focusMin, int breakMin, bool zh)
        {
            if (string.Equals(clockMode, ClockModes.Pomodoro25_5, StringComparison.OrdinalIgnoreCase))
            {
                return zh ? "番茄鐘 25-5" : "Pomodoro 25-5";
            }
            if (string.Equals(clockMode, ClockModes.Pomodoro50_10, StringComparison.OrdinalIgnoreCase))
            {
                return zh ? "長番茄鐘 50-10" : "Pomodoro 50-10";
            }
            if (string.Equals(clockMode, ClockModes.Custom, StringComparison.OrdinalIgnoreCase))
            {
                if (focusMin > 0 && breakMin > 0)
                {
                    return zh
                        ? string.Format("自訂番茄鐘 {0}-{1}", focusMin, breakMin)
                        : string.Format("Custom {0}-{1}", focusMin, breakMin);
                }
                return zh ? "自訂番茄鐘" : "Custom Pomodoro";
            }
            return zh ? "連續計時" : "Continuous";
        }

        public static string FormatEndReason(string reason, bool zh)
        {
            if (reason == "Completed") return zh ? "已達標解鎖" : "Completed";
            if (reason == "EmergencyUnlocked") return zh ? "緊急解鎖" : "Emergency Unlock";
            if (reason == "ExpiredAtReset") return zh ? "凌晨重置解鎖" : "Daily Reset";
            return reason ?? "";
        }
    }
}

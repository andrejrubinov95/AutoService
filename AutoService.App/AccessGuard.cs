using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace AutoService.App
{
    /// <summary>
    /// Помощники для ограничения доступа к элементам UI в зависимости от ролей.
    /// </summary>
    public static class AccessGuard
    {
        // ------- Public API: Control -------

        public static void VisibleIfRole(this Control control, SessionContext session, bool adminAlways = true, params string[] anyOfRoles)
            => control.Visible = IsAllowed(session.Roles, anyOfRoles, adminAlways);

        public static void EnabledIfRole(this Control control, SessionContext session, bool adminAlways = true, params string[] anyOfRoles)
            => control.Enabled = IsAllowed(session.Roles, anyOfRoles, adminAlways);

        public static void VisibleIfRole(this Control control, IReadOnlyCollection<string> roles, bool adminAlways = true, params string[] anyOfRoles)
            => control.Visible = IsAllowed(roles, anyOfRoles, adminAlways);

        public static void EnabledIfRole(this Control control, IReadOnlyCollection<string> roles, bool adminAlways = true, params string[] anyOfRoles)
            => control.Enabled = IsAllowed(roles, anyOfRoles, adminAlways);

        // ------- Public API: ToolStripItem (меню, тулбары, статусбар) -------

        public static void VisibleIfRole(this ToolStripItem item, SessionContext session, bool adminAlways = true, params string[] anyOfRoles)
            => item.Visible = IsAllowed(session.Roles, anyOfRoles, adminAlways);

        public static void EnabledIfRole(this ToolStripItem item, SessionContext session, bool adminAlways = true, params string[] anyOfRoles)
            => item.Enabled = IsAllowed(session.Roles, anyOfRoles, adminAlways);

        public static void VisibleIfRole(this ToolStripItem item, IReadOnlyCollection<string> roles, bool adminAlways = true, params string[] anyOfRoles)
            => item.Visible = IsAllowed(roles, anyOfRoles, adminAlways);

        public static void EnabledIfRole(this ToolStripItem item, IReadOnlyCollection<string> roles, bool adminAlways = true, params string[] anyOfRoles)
            => item.Enabled = IsAllowed(roles, anyOfRoles, adminAlways);

        // ------- Helpers for lists/navigation -------

        /// <summary>
        /// Фильтрует элементы ListBox по ролям. 
        /// mapping: текст пункта -> список ролей, которым он доступен.
        /// Если adminAlways=true, "role_admin" всегда может видеть пункт.
        /// </summary>
        public static void FilterListBoxByRoles(ListBox listBox, IReadOnlyCollection<string> roles,
                                                IDictionary<string, string[]> mapping, bool adminAlways = true)
        {
            if (listBox == null || mapping == null) return;

            // Сохраняем исходный порядок
            var orderedKeys = mapping.Keys.ToList();

            listBox.BeginUpdate();
            try
            {
                listBox.Items.Clear();
                foreach (var key in orderedKeys)
                {
                    var required = mapping[key] ?? Array.Empty<string>();
                    if (IsAllowed(roles, required, adminAlways))
                        listBox.Items.Add(key);
                }
            }
            finally
            {
                listBox.EndUpdate();
            }
        }

        // ------- Core check -------

        /// <summary>
        /// Возвращает true, если у пользователя есть хотя бы одна из ролей anyOfRoles.
        /// Если adminAlways=true и роли содержат "role_admin", вернёт true независимо от anyOfRoles.
        /// Пустой список anyOfRoles трактуется как "доступ всем".
        /// </summary>
        public static bool IsAllowed(IReadOnlyCollection<string> roles, string[] anyOfRoles, bool adminAlways = true)
        {
            if (roles == null) return false;

            if (adminAlways && roles.Any(r => r.Equals("role_admin", StringComparison.OrdinalIgnoreCase)))
                return true;

            if (anyOfRoles == null || anyOfRoles.Length == 0)
                return true; // нет требований — доступ открыт

            foreach (var req in anyOfRoles)
                if (roles.Any(r => r.Equals(req, StringComparison.OrdinalIgnoreCase)))
                    return true;

            return false;
        }
    }
}

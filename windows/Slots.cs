using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

partial class Shell
{
    string editorGroup = "widgets";
    double slotOffset;

    string SlotName(string id)
    {
        if (editorGroup == "menu" && CommandNames.ContainsKey(id)) return L(CommandNames[id]);
        if (editorGroup == "menu" && Titles.ContainsKey(id)) return L(Titles[id]);
        switch (id)
        {
        case "brand": return "Slendy";
        case "connection": return L("Адрес и защита");
        case "field": return L("Адресная строка");
        case "zoomBadge": return L("Масштаб");
        case "store": return "Chrome Web Store";
        case "fillLogin": return L("Подставить логин и пароль");
        case "go": return L("Перейти");
        case "sidebar": return L("Боковая панель");
        case "tabstrip": return L("Вкладки");
        case "findtab": return L("Найти вкладку");
        case "minimize": return L("Свернуть");
        case "maximize": return L("Развернуть");
        case "close": return L("Закрыть");
        case "notes": return L("Заметки");
        case "update": return L("Обновление Slendy");
        case "zoom": return L("Масштаб");
        case "clock": return L("Часы");
        case "logo": return L("Логотип");
        case "search": return L("Поиск");
        case "tiles": return L("Плитки");
        case "address": return L("Адресная строка");
        case "rail": return L("Боковая панель");
        default:
            var section = Sections.FirstOrDefault(x => x[4] == id);
            return section != null && editorGroup == "sections" ? L(section[3]) : commandButtons.ContainsKey(id)?(string)commandButtons[id].ToolTip:KeyText(id);
        }
    }

    partial void Nudge(Key key, ModifierKeys mods);
    void MoveSlot(string[] ids,int from,int to)
    {
        Edit(()=>{
            var order=ids.ToList();
            var id=order[from];
            order.RemoveAt(from);
            order.Insert(to,id);
            order.CopyTo(ids);
        });
    }
    void AddSlotEditor(StackPanel panel)
    {
        var tabs = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        foreach (var group in new[] { "widgets", "header", "commands", "address", "menu", "sections" })
        {
            string key = group;
            string title = key == "widgets" ? "Главная" : key == "header" ? "Верхняя панель" :
                           key == "commands" ? "Панели" : key == "address" ? "Адресная строка" : key == "menu" ? "Меню" : "Настройки";
            var tab = Small(title, () => { editorGroup = key; slotOffset = 0; Inspect("workspace"); });
            AutomationProperties.SetAutomationId(tab, "layout.group." + key);
            Highlight(tab, group == editorGroup);
            tabs.Children.Add(tab);
        }
        panel.Children.Add(tabs);
        panel.Children.Add(Note(editorGroup == "commands" ? "Команды ниже разделителя находятся на боковой панели." :
                                                            "Перетащите строку или используйте стрелки."));
        string[] ids = editorGroup == "widgets" ? Shape.widgets : editorGroup == "commands" ? Shape.commands :
                       editorGroup == "menu" ? Shape.menu : editorGroup == "header" ? Shape.header :
                       editorGroup == "address" ? Shape.address : Shape.order;
        var list = new StackPanel();
        for (int i = 0; i < ids.Length; i++)
        {
            string id = ids[i];
            int index = i;
            var row = new DockPanel { Background = System.Windows.Media.Brushes.Transparent, AllowDrop = true };
            Func<int, bool> allowed = destination =>
            {
                if (destination < 0 || destination >= ids.Length) return false;
                if (editorGroup != "commands") return true;
                int boundary = Array.IndexOf(ids, "rail");
                return id == "address" ? destination < boundary :
                       id != "rail" || destination > Array.IndexOf(ids, "address");
            };
            Action<int> move = destination =>
            {
                if (index == destination || !allowed(destination)) return;
                MoveSlot(ids,index,destination);
            };
            var down = Mini("\uE70D", "Вниз", () => move(index + 1));
            var up = Mini("\uE70E", "Вверх", () => move(index - 1));
            AutomationProperties.SetAutomationId(down, "layout.down." + id);
            AutomationProperties.SetAutomationId(up, "layout.up." + id);
            AutomationProperties.SetHelpText(up, SlotName(id));
            AutomationProperties.SetHelpText(down, SlotName(id));
            down.IsEnabled = allowed(index + 1);
            up.IsEnabled = allowed(index - 1);
            Put(row, down, Dock.Right);
            Put(row, up, Dock.Right);
            if (editorGroup == "widgets")
            {
                int widget = Array.IndexOf(new[] { "clock", "logo", "search", "tiles" }, id);
                int alignment = Shape.alignments[widget];
                var align = Small(new[] { "Слева", "По центру", "Справа" }[alignment], () =>
                {
                    Edit(()=>Shape.alignments[widget]=(alignment+1)%3);
                });
                Put(row, align, Dock.Right);
            }
            var name = T(SlotName(id), 13, id == "rail" ? accent : fg);
            name.Margin = new Thickness(12, 0, 0, 0);
            row.Children.Add(name);
            Point start = new Point();
            name.MouseLeftButtonDown += (o, e) => start = e.GetPosition(name);
            name.MouseMove += (o, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(name) - start).Length > 6)
                    DragDrop.DoDragDrop(name, new DataObject("SlendySlot", id), DragDropEffects.Move);
            };
            row.Drop += (o, e) =>
            {
                string source = e.Data.GetData("SlendySlot") as string;
                if (source == null || !ids.Contains(source) || source == id) return;
                int boundary = Array.IndexOf(ids, "rail");
                if (editorGroup == "commands" && (source == "address" && index >= boundary ||
                    source == "rail" && index <= Array.IndexOf(ids, "address"))) return;
                MoveSlot(ids,Array.IndexOf(ids,source),index);
                e.Handled = true;
            };
            list.Children.Add(row);
        }
        var view = new ScrollViewer { Content = list, MaxHeight = 210, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        double restore = slotOffset;
        view.Loaded += (o, e) => view.ScrollToVerticalOffset(restore);
        view.ScrollChanged += (o, e) => { if (view.IsLoaded) slotOffset = view.VerticalOffset; };
        panel.Children.Add(view);
    }
}

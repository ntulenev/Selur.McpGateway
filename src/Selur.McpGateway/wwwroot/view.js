export function createView(document) {
  function node(tag, content, className) {
    const element = document.createElement(tag);
    if (className) element.className = className;
    if (content != null) element.textContent = content;
    return element;
  }
  function button(label, action, style = "link") {
    const control = node("button", label, style);
    control.type = "button";
    control.onclick = action;
    return control;
  }
  function group(...controls) {
    const actions = node("div", null, "actions");
    actions.append(...controls);
    return actions;
  }
  function table(columns, rows, empty, help, action) {
    const sheet = node("div", null, "sheet");
    if (!rows.length) {
      const blank = node("div", null, "empty");
      blank.append(node("strong", empty), node("p", help));
      if (action) blank.append(action);
      sheet.append(blank);
      return sheet;
    }
    const grid = node("table");
    const header = grid.createTHead().insertRow();
    for (const column of columns) header.append(node("th", column));
    const body = grid.createTBody();
    for (const values of rows) {
      const row = body.insertRow();
      for (const [index, value] of values.entries()) {
        const cell = row.insertCell();
        cell.dataset.label = columns[index];
        cell.append(value);
      }
    }
    sheet.append(grid);
    return sheet;
  }
  function title(name, description, ...actions) {
    const header = node("header");
    const text = node("div");
    text.append(node("h1", name), node("p", description));
    header.append(text, group(...actions));
    return header;
  }
  function section(name, action) {
    const line = node("div", null, "section");
    line.append(node("h2", name));
    if (action) line.append(action);
    return line;
  }
  return { node, button, group, title, section, table };
}

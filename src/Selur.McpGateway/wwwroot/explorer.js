// Filters belong to the signed-in page, so navigation and refresh preserve a search.
export function createExplorer(document, view) {
  const { node, button } = view;
  const filters = new Map();

  function explore({ key, label, options, secondary, render, clock }) {
    const saved = filters.get(key) || {};
    const bar = node("div", null, "filters");
    const search = node("input");
    search.type = "search";
    search.setAttribute("aria-label", label);
    search.placeholder = label;
    search.value = saved.query || "";
    const field = node("div", null, "find");
    field.append(search, node("kbd", "/"));
    bar.append(field);
    function dropdown(config, prior) {
      if (!config) return null;
      const select = node("select");
      select.setAttribute("aria-label", config.label);
      for (const [value, name] of config.items) {
        const option = node("option", name);
        option.value = value;
        option.selected = value === prior;
        select.append(option);
      }
      select.onchange = update;
      bar.append(select);
      return select;
    }
    const primary = dropdown(options, saved.primary);
    const extra = dropdown(secondary, saved.extra);
    const count = node("span", null, "matches");
    count.setAttribute("role", "status");
    const clear = button("Reset", () => {
      search.value = "";
      for (const select of [primary, extra])
        if (select) select.selectedIndex = 0;
      search.focus();
      update();
    });
    const output = node("div");
    bar.append(clear, count);
    function update() {
      const state = {
        query: search.value,
        primary: primary?.value,
        extra: extra?.value,
      };
      filters.set(key, state);
      const query = state.query.toLowerCase().trim();
      clear.hidden = !state.query && !state.primary && !state.extra;
      const result = render({
        includes: (...values) =>
          values.some((value) => value.toLowerCase().includes(query)),
        filter: state.primary,
        sort: state.extra,
      });
      count.textContent = result.summary;
      output.replaceChildren(...result.content);
    }
    update();
    clock?.listen(update);
    search.oninput = update;
    return [bar, output];
  }

  document.addEventListener("keydown", (event) => {
    if (
      event.key !== "/" ||
      event.metaKey ||
      event.ctrlKey ||
      event.altKey ||
      event.target.matches("input,select,textarea,[contenteditable]") ||
      document.querySelector("dialog[open]")
    )
      return;
    const search = document.querySelector('#work input[type="search"]');
    if (search) {
      event.preventDefault();
      search.focus();
      search.select();
    }
  });
  return { explore, reset: () => filters.clear() };
}

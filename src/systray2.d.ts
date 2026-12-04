declare module "systray2" {
  export interface MenuItem {
    title: string;
    tooltip?: string;
    checked?: boolean;
    enabled?: boolean;
    hidden?: boolean;
    items?: MenuItem[];
    click?: () => void;
  }

  export interface Menu {
    icon: string;
    title?: string;
    tooltip?: string;
    isTemplateIcon?: boolean;
    items: MenuItem[];
  }

  export interface ClickAction {
    item: MenuItem;
    seq_id?: number;
    type?: string;
  }

  export default class SysTray {
    static separator: MenuItem;
    constructor(options: {
      menu: Menu;
      debug?: boolean;
      copyDir?: boolean;
    });
    ready(): Promise<void>;
    onClick(handler: (action: ClickAction) => void): void;
    sendAction(action: {
      type: string;
      item?: MenuItem;
      menu?: Menu;
    }): void;
    kill(exit?: boolean): void;
  }
}

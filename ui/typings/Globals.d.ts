declare module '*.module.css';

// element-class 0.2.2 ships no types; what Components/Modal/Modal.tsx uses
declare module 'element-class' {
  interface ElementClass {
    add(className: string): unknown;
    remove(className: string): unknown;
  }

  export default function elementClass(element: Element): ElementClass;
}

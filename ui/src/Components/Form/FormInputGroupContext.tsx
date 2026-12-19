// From Sonarr's Components/Form/FormInputGroupContext.tsx (GPL-3.0-or-later),
// modified for XDCCGetarr on 2026-12-19: describedBy and hasError only, no client validation.
import React, { createContext, PropsWithChildren, useMemo } from 'react';

interface FormInputGroupProviderProps extends PropsWithChildren {
  describedBy?: string;
  hasError: boolean;
}

interface FormInputGroupContextProps {
  describedBy?: string;
  hasError: boolean;
}

const FormInputGroupContext = createContext<
  FormInputGroupContextProps | undefined
>(undefined);

export function FormInputGroupProvider({
  describedBy,
  hasError,
  children,
}: FormInputGroupProviderProps) {
  const value = useMemo(() => {
    return {
      describedBy,
      hasError,
    };
  }, [describedBy, hasError]);

  return (
    <FormInputGroupContext.Provider value={value}>
      {children}
    </FormInputGroupContext.Provider>
  );
}

export function useFormInputGroup() {
  return React.useContext(FormInputGroupContext);
}
